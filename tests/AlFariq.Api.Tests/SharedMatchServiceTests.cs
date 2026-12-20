using AlFariq.Domain;
using AutoFixture;

namespace AlFariq.Api.Tests;

/// <summary>US-068 : le match publié par l'organisateur, lu par ses invités, côté serveur.</summary>
public class SharedMatchServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly InMemoryInvitationStore _store = new();
    private readonly InvitationService _service;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _matchId = Guid.NewGuid();

    public SharedMatchServiceTests() => _service = new InvitationService(_store, new FixedClock(Start));

    private static MatchSnapshot Match(string place = "Stade Nord") => new(
        Start.AddDays(3), 60, SportCatalog.FootballCode, 5, false, place, MatchStatus.Planned, ["Karim", "Sami"]);

    private async Task<Guid> JoinAsync(Guid user, InvitationTarget target = InvitationTarget.Match)
    {
        var created = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(target, _matchId, "Match", target == InvitationTarget.Match ? Start : null, null, 5, 7),
            LinkBase,
            CancellationToken.None);
        var accepted = await _service.AcceptAsync(
            user,
            new AcceptInvitationRequest(created.Link[(created.Link.LastIndexOf('/') + 1)..], "Sami"),
            CancellationToken.None);
        return accepted.Joined.InvitationId;
    }

    [Fact]
    public async Task A_guest_reads_the_match_the_organizer_published()
    {
        // Arrange
        var guest = _fixture.Create<Guid>();
        var invitation = await JoinAsync(guest);
        await _service.PublishMatchAsync(_organizer, _matchId, Match(), CancellationToken.None);

        // Act
        var shared = await _service.SharedMatchAsync(guest, invitation, CancellationToken.None);

        // Assert
        shared.InvitationId.Should().Be(invitation);
        shared.PublishedAt.Should().Be(Start);
        shared.Match.Location.Should().Be("Stade Nord");
        shared.Match.Players.Should().Equal("Karim", "Sami");
        shared.Match.PlacesLeft.Should().Be(8);
    }

    [Fact]
    public async Task Publishing_again_replaces_the_copy()
    {
        // Arrange
        var guest = _fixture.Create<Guid>();
        var invitation = await JoinAsync(guest);
        await _service.PublishMatchAsync(_organizer, _matchId, Match("Avant"), CancellationToken.None);

        // Act
        await _service.PublishMatchAsync(_organizer, _matchId, Match("Après"), CancellationToken.None);

        // Assert
        (await _service.SharedMatchAsync(guest, invitation, CancellationToken.None)).Match.Location.Should().Be("Après");
    }

    [Fact]
    public async Task Nothing_is_readable_before_the_organizer_publishes()
    {
        // Arrange
        var guest = _fixture.Create<Guid>();
        var invitation = await JoinAsync(guest);

        // Act
        var read = () => _service.SharedMatchAsync(guest, invitation, CancellationToken.None);

        // Assert
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_published");
    }

    [Fact]
    public async Task A_stranger_reads_nothing()
    {
        // Arrange
        var invitation = await JoinAsync(_fixture.Create<Guid>());
        await _service.PublishMatchAsync(_organizer, _matchId, Match(), CancellationToken.None);

        // Act
        var read = () => _service.SharedMatchAsync(_fixture.Create<Guid>(), invitation, CancellationToken.None);

        // Assert
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_found");
    }

    [Fact]
    public async Task A_team_membership_is_not_readable_as_a_match_and_the_other_way_round()
    {
        // Arrange
        var member = _fixture.Create<Guid>();
        var teamInvitation = await JoinAsync(member, InvitationTarget.Team);
        await _service.PublishMatchAsync(_organizer, _matchId, Match(), CancellationToken.None);

        // Act
        var asMatch = () => _service.SharedMatchAsync(member, teamInvitation, CancellationToken.None);

        // Assert
        (await asMatch.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_found");
    }

    [Fact]
    public async Task Stopping_the_sharing_hides_the_match()
    {
        // Arrange
        var guest = _fixture.Create<Guid>();
        var invitation = await JoinAsync(guest);
        await _service.PublishMatchAsync(_organizer, _matchId, Match(), CancellationToken.None);

        // Act
        var stopped = await _service.StopSharingMatchAsync(_organizer, _matchId, CancellationToken.None);
        var read = () => _service.SharedMatchAsync(guest, invitation, CancellationToken.None);

        // Assert
        stopped.Should().BeTrue();
        (await read.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_published");
        (await _service.ListAsync(_organizer, InvitationTarget.Match, _matchId, CancellationToken.None))
            .SharedAt.Should().BeNull();
    }

    [Fact]
    public async Task An_invalid_match_is_refused()
    {
        // Arrange
        var invalid = Match() with { PlayersPerSide = 0 };

        // Act
        var publish = () => _service.PublishMatchAsync(_organizer, _matchId, invalid, CancellationToken.None);

        // Assert
        (await publish.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("invalid");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
