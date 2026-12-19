using AlFariq.Domain;
using AlFariq.Infrastructure;
using AutoFixture;

namespace AlFariq.Api.Tests;

/// <summary>US-067 : l'équipe publiée par l'organisateur, lue par ses membres, côté serveur.</summary>
public class SharedTeamServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly InMemoryInvitationStore _store = new();
    private readonly InvitationService _service;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();

    public SharedTeamServiceTests() => _service = new InvitationService(_store, new FixedClock(Start));

    private static TeamSnapshot Team(string name = "Les Aigles") => new(
        name,
        SportCatalog.FootballCode,
        "green",
        5,
        [
            new SharedMember("Sami", TeamRole.President, "football.goalkeeper"),
            new SharedMember("Karim", TeamRole.Player, null),
        ],
        [new SharedMatch(Start.AddDays(3), "Stade Nord", 5)]);

    private async Task<Guid> JoinAsync(Guid user)
    {
        var created = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, 5, 7),
            LinkBase,
            CancellationToken.None);
        var accepted = await _service.AcceptAsync(
            user,
            new AcceptInvitationRequest(created.Link[(created.Link.LastIndexOf('/') + 1)..], "Sami"),
            CancellationToken.None);
        return accepted.Joined.InvitationId;
    }

    [Fact]
    public async Task A_member_reads_the_team_the_organizer_published()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);
        await _service.PublishTeamAsync(_organizer, _teamId, Team(), CancellationToken.None);

        // Act
        var shared = await _service.SharedTeamAsync(member, invitation, CancellationToken.None);

        // Assert
        shared.InvitationId.Should().Be(invitation);
        shared.PublishedAt.Should().Be(Start);
        shared.Team.Name.Should().Be("Les Aigles");
        shared.Team.Members.Select(m => m.Name).Should().Equal("Sami", "Karim");
        shared.Team.Members[0].Role.Should().Be(TeamRole.President);
        shared.Team.Matches.Should().ContainSingle().Which.Location.Should().Be("Stade Nord");
    }

    [Fact]
    public async Task Publishing_again_replaces_the_copy()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);
        await _service.PublishTeamAsync(_organizer, _teamId, Team("Avant"), CancellationToken.None);

        // Act
        await _service.PublishTeamAsync(_organizer, _teamId, Team("Après"), CancellationToken.None);

        // Assert
        (await _service.SharedTeamAsync(member, invitation, CancellationToken.None)).Team.Name.Should().Be("Après");
    }

    [Fact]
    public async Task Nothing_is_readable_before_the_organizer_publishes()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);

        // Act
        var read = () => _service.SharedTeamAsync(member, invitation, CancellationToken.None);

        // Assert
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_published");
    }

    [Fact]
    public async Task Someone_who_did_not_join_by_that_link_reads_nothing_and_cannot_tell_it_exists()
    {
        // Arrange
        var invitation = await JoinAsync(_fixture.Create<Guid>());
        await _service.PublishTeamAsync(_organizer, _teamId, Team(), CancellationToken.None);

        // Act
        var stranger = () => _service.SharedTeamAsync(_fixture.Create<Guid>(), invitation, CancellationToken.None);
        var unknown = () => _service.SharedTeamAsync(_fixture.Create<Guid>(), Guid.NewGuid(), CancellationToken.None);

        // Assert
        (await stranger.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_found");
        (await unknown.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_found");
    }

    [Fact]
    public async Task Another_organizers_copy_of_the_same_team_id_is_not_shown()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);
        await _service.PublishTeamAsync(Guid.NewGuid(), _teamId, Team("Autre"), CancellationToken.None);

        // Act
        var read = () => _service.SharedTeamAsync(member, invitation, CancellationToken.None);

        // Assert
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_published");
    }

    [Fact]
    public async Task A_revoked_link_keeps_its_members_able_to_read()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);
        await _service.PublishTeamAsync(_organizer, _teamId, Team(), CancellationToken.None);

        // Act
        await _service.RevokeAsync(_organizer, invitation, CancellationToken.None);
        var shared = await _service.SharedTeamAsync(member, invitation, CancellationToken.None);

        // Assert
        shared.Team.Name.Should().Be("Les Aigles");
    }

    [Fact]
    public async Task Stopping_the_sharing_hides_the_team_from_members()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);
        await _service.PublishTeamAsync(_organizer, _teamId, Team(), CancellationToken.None);

        // Act
        var stopped = await _service.StopSharingTeamAsync(_organizer, _teamId, CancellationToken.None);
        var again = await _service.StopSharingTeamAsync(_organizer, _teamId, CancellationToken.None);
        var read = () => _service.SharedTeamAsync(member, invitation, CancellationToken.None);

        // Assert
        stopped.Should().BeTrue();
        again.Should().BeFalse();
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_published");
    }

    [Fact]
    public async Task The_organizer_sees_when_the_team_was_published()
    {
        // Arrange
        await _service.PublishTeamAsync(_organizer, _teamId, Team(), CancellationToken.None);

        // Act
        var list = await _service.ListAsync(_organizer, InvitationTarget.Team, _teamId, CancellationToken.None);
        var other = await _service.ListAsync(_organizer, InvitationTarget.Team, Guid.NewGuid(), CancellationToken.None);

        // Assert
        list.SharedAt.Should().Be(Start);
        other.SharedAt.Should().BeNull();
    }

    [Fact]
    public async Task Leaving_removes_the_member_and_gives_the_place_back()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var invitation = await JoinAsync(member);
        await _service.PublishTeamAsync(_organizer, _teamId, Team(), CancellationToken.None);

        // Act
        var left = await _service.LeaveAsync(member, invitation, CancellationToken.None);
        var leftAgain = await _service.LeaveAsync(member, invitation, CancellationToken.None);
        var read = () => _service.SharedTeamAsync(member, invitation, CancellationToken.None);

        // Assert
        left.Should().BeTrue();
        leftAgain.Should().BeFalse();
        _store.Links.Single().Uses.Should().Be(0);
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_found");
        (await _service.JoinedAsync(member, CancellationToken.None)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Someone_who_never_joined_cannot_leave_and_the_places_stay_as_they_were()
    {
        // Arrange
        var invitation = await JoinAsync(_fixture.Create<Guid>());

        // Act
        var left = await _service.LeaveAsync(_fixture.Create<Guid>(), invitation, CancellationToken.None);

        // Assert
        left.Should().BeFalse();
        _store.Links.Single().Uses.Should().Be(1);
    }

    [Fact]
    public async Task An_invalid_team_is_refused_and_nothing_is_kept()
    {
        // Arrange
        var invalid = Team() with { SportCode = "curling" };

        // Act
        var publish = () => _service.PublishTeamAsync(_organizer, _teamId, invalid, CancellationToken.None);

        // Assert
        (await publish.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("invalid");
        (await _service.ListAsync(_organizer, InvitationTarget.Team, _teamId, CancellationToken.None))
            .SharedAt.Should().BeNull();
    }

    [Fact]
    public async Task An_empty_body_is_refused()
    {
        // Arrange
        TeamSnapshot? nothing = null;

        // Act
        var publish = () => _service.PublishTeamAsync(_organizer, _teamId, nothing!, CancellationToken.None);

        // Assert
        (await publish.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("invalid");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
