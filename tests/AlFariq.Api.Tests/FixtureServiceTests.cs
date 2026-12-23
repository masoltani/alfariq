using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-070 (lot 3) : le calendrier partagé, modifié à plusieurs, avec une version par match.</summary>
public class FixtureServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Friday = new(2026, 12, 25, 20, 0, 0, TimeSpan.FromHours(1));

    private readonly InMemoryInvitationStore _store = new();
    private readonly InvitationService _service;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();
    private DateTimeOffset _now = Start;

    public FixtureServiceTests() => _service = new InvitationService(_store, new Clock(this));

    private Task PublishAsync(params SharedMatch[] matches) => _service.PublishTeamAsync(
        _owner, _teamId, new TeamSnapshot("Les Aigles", SportCatalog.FootballCode, "green", 5, [], matches), CancellationToken.None);

    private async Task<(RosterScope Scope, Guid Invitation)> MemberAsync(string name, TeamRole role)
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

        return (await _service.MemberRosterScopeAsync(user, accepted.Joined.InvitationId, CancellationToken.None), accepted.Joined.InvitationId);
    }

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    [Fact]
    public async Task The_first_read_by_an_editor_takes_the_matches_of_the_published_copy()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, "Stade Nord", 5));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);

        // Act
        var view = await _service.GetFixturesAsync(coach.Scope, CancellationToken.None);

        // Assert
        view.Managed.Should().BeTrue();
        var fixture = view.Fixtures.Single();
        fixture.Location.Should().Be("Stade Nord");
        fixture.StartsAt.Should().Be(Friday);
        fixture.Version.Should().Be(1);
    }

    [Fact]
    public async Task A_player_cannot_edit_the_calendar()
    {
        // Arrange
        await PublishAsync();
        var player = await MemberAsync("Nadia", TeamRole.Player);

        // Act
        var code = await CodeOfAsync(() => _service.AddFixtureAsync(
            player.Scope, new FixtureEditRequest(Friday, null, 5), CancellationToken.None));

        // Assert
        code.Should().Be("forbidden");
    }

    [Fact]
    public async Task An_organizer_adds_a_match_and_the_journal_remembers_it()
    {
        // Arrange
        await PublishAsync();
        var organizer = await MemberAsync("Omar", TeamRole.Organizer);

        // Act
        var added = await _service.AddFixtureAsync(
            organizer.Scope, new FixtureEditRequest(Friday, "  Stade Sud ", 7), CancellationToken.None);
        var journal = await _service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        added.Location.Should().Be("Stade Sud");
        added.PlayersPerSide.Should().Be(7);
        added.UpdatedByName.Should().Be("Omar");
        journal.Entries.First().Kind.Should().Be(JournalKind.FixtureAdded);
        journal.Entries.First().Value.Should().Be(Friday.ToString("O"));
    }

    [Fact]
    public async Task Moving_a_match_with_the_version_that_was_read_raises_the_version()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, "Stade Nord", 5));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var read = (await _service.GetFixturesAsync(coach.Scope, CancellationToken.None)).Fixtures.Single();

        // Act
        var moved = await _service.UpdateFixtureAsync(
            coach.Scope, read.Id, new FixtureEditRequest(Friday.AddDays(1), null, 5, read.Version), CancellationToken.None);

        // Assert
        moved.Version.Should().Be(2);
        moved.StartsAt.Should().Be(Friday.AddDays(1));
        moved.Location.Should().BeNull();
    }

    [Fact]
    public async Task The_second_editor_of_the_same_version_is_refused_and_nothing_is_overwritten()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, "Stade Nord", 5));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var organizer = await MemberAsync("Omar", TeamRole.Organizer);
        var read = (await _service.GetFixturesAsync(coach.Scope, CancellationToken.None)).Fixtures.Single();
        await _service.UpdateFixtureAsync(
            coach.Scope, read.Id, new FixtureEditRequest(Friday, "Stade Est", 5, read.Version), CancellationToken.None);

        // Act
        var code = await CodeOfAsync(() => _service.UpdateFixtureAsync(
            organizer.Scope, read.Id, new FixtureEditRequest(Friday, "Stade Ouest", 5, read.Version), CancellationToken.None));
        var current = (await _service.GetFixturesAsync(organizer.Scope, CancellationToken.None)).Fixtures.Single();

        // Assert
        code.Should().Be("conflict");
        current.Location.Should().Be("Stade Est");
        current.UpdatedByName.Should().Be("Nadia");
    }

    [Fact]
    public async Task Removing_a_match_needs_the_current_version()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, null, 5));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        var read = (await _service.GetFixturesAsync(coach.Scope, CancellationToken.None)).Fixtures.Single();
        await _service.UpdateFixtureAsync(
            coach.Scope, read.Id, new FixtureEditRequest(Friday, "Stade", 5, read.Version), CancellationToken.None);

        // Act
        var stale = await CodeOfAsync(() => _service.RemoveFixtureAsync(coach.Scope, read.Id, read.Version, CancellationToken.None));
        await _service.RemoveFixtureAsync(coach.Scope, read.Id, read.Version + 1, CancellationToken.None);
        var view = await _service.GetFixturesAsync(coach.Scope, CancellationToken.None);

        // Assert
        stale.Should().Be("conflict");
        view.Fixtures.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public async Task A_format_out_of_range_is_refused(int players)
    {
        // Arrange
        await PublishAsync();
        var owner = InvitationService.OwnerRosterScope(_owner, _teamId);

        // Act
        var code = await CodeOfAsync(() => _service.AddFixtureAsync(
            owner, new FixtureEditRequest(Friday, null, players), CancellationToken.None));

        // Assert
        code.Should().Be("invalid");
    }

    [Fact]
    public async Task The_calendar_is_limited_to_the_number_of_matches_a_copy_can_hold()
    {
        // Arrange
        await PublishAsync();
        var owner = InvitationService.OwnerRosterScope(_owner, _teamId);
        for (var i = 0; i < SharedTeamRules.MaxMatches; i++)
        {
            await _service.AddFixtureAsync(owner, new FixtureEditRequest(Friday.AddDays(i), null, 5), CancellationToken.None);
        }

        // Act
        var code = await CodeOfAsync(() => _service.AddFixtureAsync(
            owner, new FixtureEditRequest(Friday.AddDays(100), null, 5), CancellationToken.None));

        // Assert
        code.Should().Be("invalid");
    }

    [Fact]
    public async Task Members_see_the_upcoming_managed_matches_and_republishing_does_not_replace_them()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, "Stade Nord", 5));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        await _service.AddFixtureAsync(coach.Scope, new FixtureEditRequest(Friday.AddDays(7), "Stade Sud", 5), CancellationToken.None);
        await _service.AddFixtureAsync(coach.Scope, new FixtureEditRequest(Start.AddDays(-30), "Passé", 5), CancellationToken.None);

        // Act
        await PublishAsync(new SharedMatch(Friday.AddDays(40), "Autre", 5));
        var shared = await _service.SharedTeamAsync(coach.Scope.ActorId, coach.Invitation, CancellationToken.None);

        // Assert
        shared.FixturesManaged.Should().BeTrue();
        shared.Team.Matches.Select(match => match.Location).Should().Equal("Stade Nord", "Stade Sud");
    }

    [Fact]
    public async Task After_the_owner_takes_the_calendar_back_republishing_replaces_it_again()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, "Stade Nord", 5));
        var coach = await MemberAsync("Nadia", TeamRole.Coach);
        await _service.GetFixturesAsync(coach.Scope, CancellationToken.None);
        var released = await _service.ReleaseFixturesAsync(_owner, _teamId, CancellationToken.None);
        var again = await _service.ReleaseFixturesAsync(_owner, _teamId, CancellationToken.None);

        // Act
        await PublishAsync(new SharedMatch(Friday.AddDays(40), "Autre", 5));
        var shared = await _service.SharedTeamAsync(coach.Scope.ActorId, coach.Invitation, CancellationToken.None);

        // Assert
        released.Should().BeTrue();
        again.Should().BeFalse();
        shared.FixturesManaged.Should().BeFalse();
        shared.Team.Matches.Single().Location.Should().Be("Autre");
    }

    [Fact]
    public async Task Editing_the_calendar_leaves_the_squad_unmanaged()
    {
        // Arrange
        await PublishAsync();
        var coach = await MemberAsync("Nadia", TeamRole.Coach);

        // Act
        await _service.GetFixturesAsync(coach.Scope, CancellationToken.None);
        var shared = await _service.SharedTeamAsync(coach.Scope.ActorId, coach.Invitation, CancellationToken.None);

        // Assert
        shared.FixturesManaged.Should().BeTrue();
        shared.RosterManaged.Should().BeFalse();
    }

    private sealed class Clock : TimeProvider
    {
        private readonly FixtureServiceTests _tests;

        public Clock(FixtureServiceTests tests) => _tests = tests;

        public override DateTimeOffset GetUtcNow() => _tests._now = _tests._now.AddSeconds(1);
    }

    [Fact]
    public async Task Peeking_at_the_calendar_does_not_make_the_server_manage_it()
    {
        // Arrange
        await PublishAsync(new SharedMatch(Friday, "Stade Nord", 5));
        var owner = InvitationService.OwnerRosterScope(_owner, _teamId);

        // Act
        var peeked = await _service.GetFixturesAsync(owner, CancellationToken.None, peek: true);

        // Assert
        peeked.Managed.Should().BeFalse();
        peeked.Fixtures.Should().BeEmpty();
    }
}
