using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-070 (lot 1) : le journal raconte qui a publié, rejoint, quitté, changé un rôle, créé ou révoqué un lien.</summary>
public class ChangeJournalTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryInvitationStore _store = new();
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();
    private DateTimeOffset _now = Start;
    private bool _ticking = true;

    private InvitationService Service() => new(_store, new Clock(() =>
    {
        // Chaque lecture de l'horloge avance d'une seconde : les lignes du journal ont des dates distinctes.
        var current = _now;
        if (_ticking)
        {
            _now = _now.AddSeconds(1);
        }

        return current;
    }));

    private static TeamSnapshot Team() => new("Les Aigles", SportCatalog.FootballCode, "green", 5, [], []);

    private async Task<(Guid User, Guid Invitation, string Token)> JoinAsync(InvitationService service, string name)
    {
        var created = await service.CreateAsync(
            _owner,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();
        var accepted = await service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);
        return (user, accepted.Joined.InvitationId, token);
    }

    private async Task<IReadOnlyList<JournalKind>> OwnerKindsAsync(InvitationService service) =>
        (await service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None))
            .Entries.Select(entry => entry.Kind).Reverse().ToList();

    [Fact]
    public async Task The_first_publication_is_logged_as_published_and_the_next_ones_as_updated()
    {
        // Arrange
        var service = Service();

        // Act
        await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);
        await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);

        // Assert
        (await OwnerKindsAsync(service)).Should().Equal(JournalKind.Published, JournalKind.Updated);
    }

    [Fact]
    public async Task Stopping_the_sharing_is_logged_only_when_something_was_shared()
    {
        // Arrange
        var service = Service();
        await service.StopSharingTeamAsync(_owner, _teamId, CancellationToken.None);
        await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);

        // Act
        await service.StopSharingTeamAsync(_owner, _teamId, CancellationToken.None);

        // Assert
        (await OwnerKindsAsync(service)).Should().Equal(JournalKind.Published, JournalKind.StoppedSharing);
    }

    [Fact]
    public async Task Joining_leaving_and_changing_a_role_are_logged_with_the_names()
    {
        // Arrange
        var service = Service();
        var guest = await JoinAsync(service, "Sami");

        // Act
        await service.SetMemberRoleAsync(_owner, _teamId, guest.User, new SetRoleRequest(TeamRole.Coach), CancellationToken.None);
        await service.LeaveAsync(guest.User, guest.Invitation, CancellationToken.None);
        var journal = await service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        var entries = journal.Entries.Reverse().ToList();
        entries.Select(entry => entry.Kind).Should().Equal(
            JournalKind.LinkCreated, JournalKind.MemberJoined, JournalKind.RoleChanged, JournalKind.MemberLeft);
        entries[1].ActorName.Should().Be("Sami");
        entries[1].ActorId.Should().Be(guest.User);
        entries[2].SubjectName.Should().Be("Sami");
        entries[2].Value.Should().Be("Coach");
        entries[2].ActorId.Should().Be(_owner);
        entries[3].ActorName.Should().Be("Sami");
    }

    [Fact]
    public async Task Creating_and_revoking_a_link_are_logged_and_a_second_revocation_is_not()
    {
        // Arrange
        var service = Service();
        var created = await service.CreateAsync(
            _owner,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, 5, 7, TeamRole.Coach),
            LinkBase,
            CancellationToken.None);

        // Act
        await service.RevokeAsync(_owner, created.Invitation.Id, CancellationToken.None);
        await service.RevokeAsync(_owner, created.Invitation.Id, CancellationToken.None);
        var journal = await service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        journal.Entries.Select(entry => entry.Kind).Reverse().Should().Equal(JournalKind.LinkCreated, JournalKind.LinkRevoked);
        journal.Entries.Last().Value.Should().Be("Coach");
    }

    [Fact]
    public async Task A_member_sees_the_journal_without_the_lines_about_links()
    {
        // Arrange
        var service = Service();
        await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);
        var guest = await JoinAsync(service, "Sami");

        // Act
        var journal = await service.JoinedJournalAsync(guest.User, guest.Invitation, CancellationToken.None);

        // Assert
        journal.Entries.Select(entry => entry.Kind).Reverse().Should().Equal(JournalKind.Published, JournalKind.MemberJoined);
    }

    [Fact]
    public async Task Someone_who_is_not_a_member_cannot_read_the_journal()
    {
        // Arrange
        var service = Service();
        var guest = await JoinAsync(service, "Sami");

        // Act
        var code = (await ((Func<Task>)(() => service.JoinedJournalAsync(Guid.NewGuid(), guest.Invitation, CancellationToken.None)))
            .Should().ThrowAsync<InvitationRequestException>()).Which.Code;

        // Assert
        code.Should().Be("not_found");
    }

    [Fact]
    public async Task The_journal_of_another_owner_stays_empty()
    {
        // Arrange
        var service = Service();
        await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);

        // Act
        var journal = await service.JournalAsync(Guid.NewGuid(), InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        journal.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_link_created_by_a_member_is_logged_under_his_name()
    {
        // Arrange
        var service = Service();
        var guest = await JoinAsync(service, "Sami");
        await service.SetMemberRoleAsync(_owner, _teamId, guest.User, new SetRoleRequest(TeamRole.Coach), CancellationToken.None);

        // Act
        await service.CreateMemberLinkAsync(
            guest.User, guest.Invitation, new CreateMemberLinkRequest(5, 7), LinkBase, CancellationToken.None);
        var last = (await service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None)).Entries.First();

        // Assert
        last.Kind.Should().Be(JournalKind.LinkCreated);
        last.ActorId.Should().Be(guest.User);
        last.ActorName.Should().Be("Sami");
    }

    [Fact]
    public async Task The_journal_keeps_the_latest_lines_only()
    {
        // Arrange
        _ticking = false;
        var service = Service();

        // Act
        for (var i = 0; i < JournalRules.MaxEntries + 5; i++)
        {
            _now = Start.AddMinutes(i);
            await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);
        }

        var journal = await service.JournalAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        journal.Entries.Count.Should().Be(JournalRules.MaxEntries);
        journal.Entries.First().At.Should().Be(Start.AddMinutes(JournalRules.MaxEntries + 4));
    }

    [Fact]
    public async Task A_failing_journal_never_breaks_the_action_it_tells()
    {
        // Arrange
        _store.FailJournal = true;
        var service = Service();

        // Act
        var published = await service.PublishTeamAsync(_owner, _teamId, Team(), CancellationToken.None);

        // Assert
        (published.PublishedAt >= Start).Should().BeTrue();
    }

    private sealed class Clock : TimeProvider
    {
        private readonly Func<DateTimeOffset> _now;

        public Clock(Func<DateTimeOffset> now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now();
    }
}
