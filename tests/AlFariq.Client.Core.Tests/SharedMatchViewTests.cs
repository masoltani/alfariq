using System.Net;
using System.Text.Json;
using AlFariq.Application;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-068 : voir le match auquel on est invité, avec une copie gardée pour le hors ligne.</summary>
public sealed class SharedMatchViewTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly StubHttpHandler _server = new();
    private readonly FakeAccount _account = new();
    private readonly InMemoryDocumentStore _store = new();

    private InvitationClient Client() =>
        new(new HttpClient(_server), new SyncOptions { ApiUrl = "https://api.example.test" }, _account);

    private SharedViewService Service() => new(Client(), _store, _account);

    private static MatchSnapshot Match(string place = "Stade Nord") => new(
        Now.AddDays(3), 60, SportCatalog.FootballCode, 5, false, place, MatchStatus.Planned, ["Karim", "Sami"]);

    private void ServerReturnsMatch(Guid id, string place = "Stade Nord") =>
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new SharedMatchView(id, Match(place), Now), Web));

    [Fact]
    public async Task The_match_is_read_from_the_server_with_the_session_token()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsMatch(id);

        // Act
        var result = await Service().MatchAsync(id);

        // Assert
        result.Succeeded.Should().BeTrue();
        result.FromCache.Should().BeFalse();
        result.Value!.Match.Players.Should().Equal("Karim", "Sami");
        result.Value.Match.Status.Should().Be(MatchStatus.Planned);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/joined/{id}/match");
        sent.Bearer.Should().Be("token");
    }

    [Fact]
    public async Task Without_network_the_last_copy_is_shown_and_marked_as_such()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsMatch(id, "Copie");
        await Service().MatchAsync(id);
        _server.Fail();

        // Act
        var result = await Service().MatchAsync(id);

        // Assert
        result.FromCache.Should().BeTrue();
        result.Value!.Match.Location.Should().Be("Copie");
    }

    [Fact]
    public async Task When_the_server_says_I_am_no_longer_a_guest_the_copy_is_forgotten()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsMatch(id);
        await Service().MatchAsync(id);
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.NotFound, JsonSerializer.Serialize(new Dictionary<string, object?> { ["code"] = "not_found" }));

        // Act
        var gone = await Service().MatchAsync(id);
        _server.Fail();
        var offline = await Service().MatchAsync(id);

        // Assert
        gone.Problem.Should().Be(InvitationProblem.NotFound);
        offline.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Leaving_forgets_the_match_copy_too()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsMatch(id);
        await Service().MatchAsync(id);
        _server.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var left = await Service().LeaveAsync(id);
        _server.Fail();
        var offline = await Service().MatchAsync(id);

        // Assert
        left.Succeeded.Should().BeTrue();
        offline.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Publishing_the_match_puts_the_snapshot_to_the_server()
    {
        // Arrange
        var matchId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new SnapshotPublished(Now), Web));

        // Act
        var result = await Client().PublishMatchAsync(matchId, Match());

        // Assert
        result.Value!.PublishedAt.Should().Be(Now);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Put);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/shared/match/{matchId}");
        sent.Body.Should().Contain("\"location\":\"Stade Nord\"").And.Contain("\"status\":\"Planned\"");
    }

    [Fact]
    public async Task Stopping_the_sharing_deletes_the_match_copy_on_the_server()
    {
        // Arrange
        var matchId = _fixture.Create<Guid>();
        _server.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var result = await Client().StopSharingMatchAsync(matchId);

        // Assert
        result.Succeeded.Should().BeTrue();
        _server.Requests.Single().Method.Should().Be(HttpMethod.Delete);
        _server.Requests.Single().Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/shared/match/{matchId}");
    }

    [Fact]
    public void The_match_copy_carries_the_registered_names_sorted_and_nothing_private()
    {
        // Arrange
        var match = new Match
        {
            StartsAt = Now.AddDays(1), PlayersPerSide = 5, Location = " Stade ", Notes = "secret", Status = MatchStatus.Planned,
        };
        TeamLineup Team(TeamSide side, params Player[] players) => new(
            side, null, "blue", players, null, new Dictionary<int, Player>(), new Dictionary<Guid, string>());
        var lineup = new MatchLineup(
            match,
            Team(TeamSide.A, new Player { Name = "sami" }),
            Team(TeamSide.B, new Player { Name = "Amine", Level = 5 }),
            [new Player { Name = "Karim" }]);

        // Act
        var snapshot = TeamSnapshotBuilder.Build(lineup);

        // Assert
        snapshot.Players.Should().Equal("Amine", "Karim", "sami");
        snapshot.Location.Should().Be("Stade");
        snapshot.Expected.Should().Be(10);
        JsonSerializer.Serialize(snapshot, Web).Should().NotContain("secret").And.NotContain("level");
        SharedMatchRules.Validate(snapshot).Should().BeNull();
    }

    [Fact]
    public async Task Answering_posts_the_answer_and_updates_the_copy_kept_for_offline_use()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsMatch(id);
        await Service().MatchAsync(id);
        var rsvp = new MatchRsvp(RsvpResponse.Maybe, 1, 2, 0, Now.AddDays(2), null);
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(rsvp, Web));
        _server.Requests.Clear();

        // Act
        var result = await Service().RespondAsync(id, RsvpAnswer.Maybe);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        _server.Fail();
        var offline = await Service().MatchAsync(id);

        // Assert
        result.Value!.MyResponse.Should().Be(RsvpResponse.Maybe);
        sent.Method.Should().Be(HttpMethod.Post);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/joined/{id}/respond");
        sent.Body.Should().Contain("\"answer\":\"Maybe\"");
        offline.FromCache.Should().BeTrue();
        offline.Value!.Rsvp!.MyResponse.Should().Be(RsvpResponse.Maybe);
    }

    [Theory]
    [InlineData("locked", InvitationProblem.Locked)]
    [InlineData("closed", InvitationProblem.Closed)]
    public async Task The_server_reasons_for_refusing_an_answer_are_told_apart(string code, InvitationProblem expected)
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.Conflict, JsonSerializer.Serialize(new Dictionary<string, object?> { ["code"] = code }));

        // Act
        var result = await Service().RespondAsync(_fixture.Create<Guid>(), RsvpAnswer.Yes);

        // Assert
        result.Problem.Should().Be(expected);
    }

    [Fact]
    public async Task Answering_without_network_is_reported_and_nothing_is_queued()
    {
        // Arrange
        _server.Fail();

        // Act
        var result = await Service().RespondAsync(_fixture.Create<Guid>(), RsvpAnswer.Yes);

        // Assert
        result.Problem.Should().Be(InvitationProblem.Offline);
    }
}
