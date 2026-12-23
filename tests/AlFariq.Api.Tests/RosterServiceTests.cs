using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-070 (lot 2) : l'effectif partagé, modifié à plusieurs, avec une version par joueur.</summary>
public class RosterServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly string Goalkeeper = SportCatalog.Find(SportCatalog.FootballCode)!.PositionCodes[0];

    private readonly InMemoryInvitationStore _store = new();
    private readonly InvitationService _service;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();
    private DateTimeOffset _now = Start;

    public RosterServiceTests() => _service = new InvitationService(_store, new Clock(this));

    private static TeamSnapshot Team(params SharedMember[] members) => new(
        "Les Aigles", SportCatalog.FootballCode, "green", 5, members, []);

    private Task PublishAsync(params SharedMember[] members) =>
        _service.PublishTeamAsync(_owner, _teamId, Team(members), CancellationToken.None);

    private async Task<RosterScope> MemberAsync(string name, TeamRole role)
    {
        var created = await _service.CreateAsync(
            _owner,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();
        var accepted = await _service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);
        if (role != TeamRole.Player)
        {
            await _service.SetMemberRoleAsync(_owner, _teamId, user, new SetRoleRequest(role), CancellationToken.None);
        }

        return await _service.MemberRosterScopeAsync(user, accepted.Joined.InvitationId, CancellationToken.None);
    }

    private RosterScope Owner() => InvitationService.OwnerRosterScope(_owner, _teamId);

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    [Fact]
    public async Task The_first_read_by_an_editor_takes_the_squad_of_the_published_copy()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, Goalkeeper), new SharedMember("Sami", TeamRole.Coach, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);

        // Act
        var view = await _service.GetRosterAsync(coach, CancellationToken.None);

        // Assert
        view.Managed.Should().BeTrue();
        view.SportCode.Should().Be(SportCatalog.FootballCode);
        view.Members.Select(member => member.Name).Should().Equal("Karim", "Sami");
        view.Members.Should().OnlyContain(member => member.Version == 1);
    }

    [Fact]
    public async Task A_player_cannot_open_or_edit_the_squad()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var player = await MemberAsync("Nadia", TeamRole.Player);

        // Act
        var read = await CodeOfAsync(() => _service.GetRosterAsync(player, CancellationToken.None));
        var add = await CodeOfAsync(() => _service.AddRosterMemberAsync(player, new RosterEditRequest("Yanis", null), CancellationToken.None));

        // Assert
        read.Should().Be("forbidden");
        add.Should().Be("forbidden");
    }

    [Fact]
    public async Task Nothing_can_be_edited_before_the_team_is_published()
    {
        // Arrange
        var owner = Owner();

        // Act
        var code = await CodeOfAsync(() => _service.GetRosterAsync(owner, CancellationToken.None));

        // Assert
        code.Should().Be("not_published");
    }

    [Fact]
    public async Task Someone_who_is_not_a_member_has_no_scope()
    {
        // Arrange
        await PublishAsync();

        // Act
        var code = await CodeOfAsync(() => _service.MemberRosterScopeAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));

        // Assert
        code.Should().Be("not_found");
    }

    [Fact]
    public async Task An_organizer_adds_a_player_and_the_journal_remembers_who()
    {
        // Arrange
        await PublishAsync();
        var organizer = await MemberAsync("Nadia", TeamRole.Organizer);

        // Act
        var added = await _service.AddRosterMemberAsync(organizer, new RosterEditRequest("  Yanis ", Goalkeeper), CancellationToken.None);
        var journal = await _service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        added.Name.Should().Be("Yanis");
        added.Version.Should().Be(1);
        added.UpdatedByName.Should().Be("Nadia");
        journal.Entries.First().Kind.Should().Be(JournalKind.RosterAdded);
        journal.Entries.First().SubjectName.Should().Be("Yanis");
        journal.Entries.First().ActorName.Should().Be("Nadia");
    }

    [Fact]
    public async Task An_edit_with_the_version_that_was_read_is_written_and_raises_the_version()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var karim = (await _service.GetRosterAsync(coach, CancellationToken.None)).Members.Single();

        // Act
        var updated = await _service.UpdateRosterMemberAsync(
            coach, karim.Id, new RosterEditRequest("Karim B.", Goalkeeper, karim.Version), CancellationToken.None);

        // Assert
        updated.Version.Should().Be(2);
        updated.Name.Should().Be("Karim B.");
        updated.PositionCode.Should().Be(Goalkeeper);
        updated.UpdatedByName.Should().Be("Nadia");
    }

    [Fact]
    public async Task The_second_editor_of_the_same_version_is_refused_and_nothing_is_overwritten()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var organizer = await MemberAsync("Omar", TeamRole.Organizer);
        var read = (await _service.GetRosterAsync(coach, CancellationToken.None)).Members.Single();
        await _service.UpdateRosterMemberAsync(
            coach, read.Id, new RosterEditRequest("Karim par Nadia", null, read.Version), CancellationToken.None);

        // Act
        var code = await CodeOfAsync(() => _service.UpdateRosterMemberAsync(
            organizer, read.Id, new RosterEditRequest("Karim par Omar", null, read.Version), CancellationToken.None));
        var current = (await _service.GetRosterAsync(organizer, CancellationToken.None)).Members.Single();

        // Assert
        code.Should().Be("conflict");
        current.Name.Should().Be("Karim par Nadia");
        current.Version.Should().Be(2);
        current.UpdatedByName.Should().Be("Nadia");
    }

    [Fact]
    public async Task Removing_a_player_needs_the_current_version_too()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var karim = (await _service.GetRosterAsync(coach, CancellationToken.None)).Members.Single();
        await _service.UpdateRosterMemberAsync(
            coach, karim.Id, new RosterEditRequest("Karim B.", null, karim.Version), CancellationToken.None);

        // Act
        var stale = await CodeOfAsync(() => _service.RemoveRosterMemberAsync(coach, karim.Id, karim.Version, CancellationToken.None));
        await _service.RemoveRosterMemberAsync(coach, karim.Id, karim.Version + 1, CancellationToken.None);
        var view = await _service.GetRosterAsync(coach, CancellationToken.None);

        // Assert
        stale.Should().Be("conflict");
        view.Members.Should().BeEmpty();
    }

    [Fact]
    public async Task Editing_a_player_who_was_removed_says_he_is_gone()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var karim = (await _service.GetRosterAsync(coach, CancellationToken.None)).Members.Single();
        await _service.RemoveRosterMemberAsync(coach, karim.Id, karim.Version, CancellationToken.None);

        // Act
        var code = await CodeOfAsync(() => _service.UpdateRosterMemberAsync(
            coach, karim.Id, new RosterEditRequest("Karim", null, karim.Version), CancellationToken.None));

        // Assert
        code.Should().Be("not_found");
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("Karim", "inconnu.poste")]
    public async Task An_invalid_name_or_position_is_refused(string name, string? position)
    {
        // Arrange
        await PublishAsync();
        var owner = Owner();

        // Act
        var code = await CodeOfAsync(() => _service.AddRosterMemberAsync(owner, new RosterEditRequest(name, position), CancellationToken.None));

        // Assert
        code.Should().Be("invalid");
    }

    [Fact]
    public async Task Members_see_the_managed_squad_and_republishing_does_not_replace_it()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        await _service.AddRosterMemberAsync(coach, new RosterEditRequest("Yanis", null), CancellationToken.None);

        // Act
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null), new SharedMember("Autre", TeamRole.Player, null));
        var shared = await _service.SharedTeamAsync(coach.ActorId, (await _service.JoinedAsync(coach.ActorId, CancellationToken.None)).Items.Single().InvitationId, CancellationToken.None);

        // Assert
        shared.RosterManaged.Should().BeTrue();
        shared.Team.Members.Select(member => member.Name).Should().Equal("Karim", "Yanis");
    }

    [Fact]
    public async Task After_the_owner_takes_the_squad_back_republishing_replaces_it_again()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        await _service.AddRosterMemberAsync(coach, new RosterEditRequest("Yanis", null), CancellationToken.None);
        var released = await _service.ReleaseRosterAsync(_owner, _teamId, CancellationToken.None);
        var again = await _service.ReleaseRosterAsync(_owner, _teamId, CancellationToken.None);

        // Act
        await PublishAsync(new SharedMember("Autre", TeamRole.Player, null));
        var shared = await _service.SharedTeamAsync(
            coach.ActorId, (await _service.JoinedAsync(coach.ActorId, CancellationToken.None)).Items.Single().InvitationId, CancellationToken.None);

        // Assert
        released.Should().BeTrue();
        again.Should().BeFalse();
        shared.RosterManaged.Should().BeFalse();
        shared.Team.Members.Select(member => member.Name).Should().Equal("Autre");
    }

    [Fact]
    public async Task The_owner_edits_as_the_president()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, null));
        var owner = Owner();

        // Act
        var added = await _service.AddRosterMemberAsync(owner, new RosterEditRequest("Yanis", null), CancellationToken.None);
        var journal = await _service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        added.UpdatedByName.Should().BeNull();
        journal.Entries.First().ActorId.Should().Be(_owner);
    }

    private sealed class Clock : TimeProvider
    {
        private readonly RosterServiceTests _tests;

        public Clock(RosterServiceTests tests) => _tests = tests;

        public override DateTimeOffset GetUtcNow() => _tests._now = _tests._now.AddSeconds(1);
    }

    [Fact]
    public async Task Peeking_at_the_squad_does_not_make_the_server_manage_it()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, Goalkeeper));

        // Act
        var peeked = await _service.GetRosterAsync(Owner(), CancellationToken.None, peek: true);
        var again = await _service.GetRosterAsync(Owner(), CancellationToken.None, peek: true);

        // Assert
        peeked.Managed.Should().BeFalse();
        peeked.Members.Should().BeEmpty();
        again.Managed.Should().BeFalse();
    }

    [Fact]
    public async Task Peeking_after_the_server_took_the_squad_shows_its_rows()
    {
        // Arrange
        await PublishAsync(new SharedMember("Karim", TeamRole.Player, Goalkeeper));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        await _service.GetRosterAsync(coach, CancellationToken.None);

        // Act
        var peeked = await _service.GetRosterAsync(Owner(), CancellationToken.None, peek: true);

        // Assert
        peeked.Managed.Should().BeTrue();
        peeked.Members.Select(member => member.Name).Should().Equal("Karim");
    }
}
