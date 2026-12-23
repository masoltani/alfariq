using System.Net;
using System.Text.Json;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-026 : l'appel de l'API d'invitations depuis l'appli.</summary>
public sealed class InvitationClientTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly StubHttpHandler _server = new();
    private readonly FakeAccount _account = new();

    private InvitationClient Client(string? apiUrl = "https://api.example.test") =>
        new(new HttpClient(_server), new SyncOptions { ApiUrl = apiUrl }, _account);

    private CreateInvitationRequest TeamRequest() =>
        new(InvitationTarget.Team, _fixture.Create<Guid>(), "Les Aigles", null, null, 5, 7);

    private static InvitationInfo Info(Guid id, InvitationTarget target = InvitationTarget.Team) =>
        new(id, target, Guid.NewGuid(), "Les Aigles", null, null, 5, 0, Now.AddDays(7), Now, InvitationStatus.Active);

    private static string Problem(int status, string? code) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["status"] = status, ["code"] = code });

    [Fact]
    public async Task Creating_a_link_posts_the_request_with_the_session_token_and_returns_the_link()
    {
        // Arrange
        var created = new CreatedInvitation(Info(_fixture.Create<Guid>()), "https://api.example.test/i/abc");
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.Created, JsonSerializer.Serialize(created, Web));
        var request = TeamRequest();

        // Act
        var result = await Client().CreateAsync(request);

        // Assert
        result.Succeeded.Should().BeTrue();
        result.Value!.Link.Should().Be("https://api.example.test/i/abc");
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.Uri.AbsoluteUri.Should().Be("https://api.example.test/invitations");
        sent.Bearer.Should().Be("token");
        sent.Body.Should().Contain("\"maxUses\":5").And.Contain("\"target\":\"Team\"");
    }

    [Fact]
    public async Task The_preview_needs_no_account_and_sends_no_token()
    {
        // Arrange
        _account.Session = null;
        var preview = new InvitationPreview(
            InvitationTarget.Match, "Jeudi", Now, "Stade Nord", 4, Now.AddDays(1), InvitationStatus.Active);
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(preview, Web));

        // Act
        var result = await Client().PreviewAsync("abc");

        // Assert
        result.Value!.Title.Should().Be("Jeudi");
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Bearer.Should().BeNull();
        sent.Uri.AbsoluteUri.Should().Be("https://api.example.test/invitations/preview");
    }

    [Fact]
    public async Task Accepting_keeps_the_token_out_of_the_address()
    {
        // Arrange
        var joined = new AcceptedInvitation(
            new JoinedInvitation(Guid.NewGuid(), InvitationTarget.Team, Guid.NewGuid(), "Les Aigles", null, null, TeamRole.Player, Now),
            false);
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(joined, Web));

        // Act
        var result = await Client().AcceptAsync("secret-token", "Sami");

        // Assert
        result.Value!.Joined.Role.Should().Be(TeamRole.Player);
        var sent = _server.Requests.Single();
        sent.Uri.AbsoluteUri.Should().NotContain("secret-token");
        sent.Body.Should().Contain("secret-token").And.Contain("Sami");
    }

    [Fact]
    public async Task Listing_asks_for_one_team_or_match()
    {
        // Arrange
        var targetId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new InvitationList([], []), Web));

        // Act
        var result = await Client().ListAsync(InvitationTarget.Match, targetId);

        // Assert
        result.Succeeded.Should().BeTrue();
        _server.Requests.Single().Uri.PathAndQuery.Should().Be($"/invitations?target=Match&targetId={targetId}");
    }

    [Fact]
    public async Task Revoking_a_link_succeeds_on_no_content()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        _server.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var result = await Client().RevokeAsync(id);

        // Assert
        result.Value.Should().BeTrue();
        _server.Requests.Single().Method.Should().Be(HttpMethod.Delete);
        _server.Requests.Single().Uri.AbsolutePath.Should().Be($"/invitations/{id}");
    }

    [Fact]
    public async Task Without_an_api_nothing_is_sent_and_invitations_are_unavailable()
    {
        // Arrange
        var client = Client(apiUrl: null);

        // Act
        var result = await client.CreateAsync(TeamRequest());

        // Assert
        client.IsAvailable.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.Unavailable);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Signed_out_an_action_that_needs_an_account_is_not_sent()
    {
        // Arrange
        _account.Session = null;

        // Act
        var result = await Client().CreateAsync(TeamRequest());

        // Assert
        result.Problem.Should().Be(InvitationProblem.Unauthorized);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task An_unreachable_server_is_reported_as_offline()
    {
        // Arrange
        _server.Fail();

        // Act
        var result = await Client().CreateAsync(TeamRequest());

        // Assert
        result.Problem.Should().Be(InvitationProblem.Offline);
    }

    [Theory]
    [InlineData(409, "full", InvitationProblem.Full)]
    [InlineData(410, "revoked", InvitationProblem.Revoked)]
    [InlineData(410, "expired", InvitationProblem.Expired)]
    [InlineData(409, "own", InvitationProblem.Own)]
    [InlineData(409, "too_many", InvitationProblem.TooMany)]
    [InlineData(404, "not_found", InvitationProblem.NotFound)]
    [InlineData(400, "invalid", InvitationProblem.Invalid)]
    [InlineData(401, null, InvitationProblem.Unauthorized)]
    [InlineData(404, null, InvitationProblem.NotFound)]
    [InlineData(410, null, InvitationProblem.Expired)]
    [InlineData(429, null, InvitationProblem.TooMany)]
    [InlineData(503, null, InvitationProblem.Unavailable)]
    [InlineData(500, null, InvitationProblem.Server)]
    public async Task The_server_answer_becomes_a_problem_the_screen_can_explain(
        int status, string? code, InvitationProblem expected)
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json((HttpStatusCode)status, Problem(status, code));

        // Act
        var result = await Client().AcceptAsync("token", "Sami");

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(expected);
    }

    [Fact]
    public async Task An_answer_that_is_not_json_is_a_server_problem()
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, "<html>pas du json</html>");

        // Act
        var result = await Client().JoinedAsync();

        // Assert
        result.Problem.Should().Be(InvitationProblem.Server);
    }

    [Fact]
    public async Task The_owner_reads_the_journal_of_a_team_or_a_match()
    {
        // Arrange
        var targetId = _fixture.Create<Guid>();
        var journal = new JournalList([new JournalEntry(
            _fixture.Create<Guid>(), JournalKind.MemberJoined, _fixture.Create<Guid>(), "Sami", null, null, Now)]);
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(journal, Web));

        // Act
        var result = await Client().GetJournalAsync(InvitationTarget.Team, targetId);

        // Assert
        result.Succeeded.Should().BeTrue();
        result.Value!.Entries.Single().ActorName.Should().Be("Sami");
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Get);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/journal?target=Team&targetId={targetId}");
    }

    [Fact]
    public async Task A_member_reads_the_journal_through_his_membership()
    {
        // Arrange
        var invitationId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new JournalList([]), Web));

        // Act
        var result = await Client().GetJoinedJournalAsync(invitationId);

        // Assert
        result.Succeeded.Should().BeTrue();
        result.Value!.Entries.Should().BeEmpty();
        _server.Requests.Should().ContainSingle().Subject.Uri.AbsoluteUri
            .Should().Be($"https://api.example.test/invitations/joined/{invitationId}/journal");
    }

    [Fact]
    public async Task Editing_a_player_of_a_joined_team_puts_the_version_and_reads_a_conflict()
    {
        // Arrange
        var invitationId = _fixture.Create<Guid>();
        var memberId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.Conflict, Problem(409, "conflict"));

        // Act
        var result = await Client().UpdateRosterMemberAsync(
            RosterTarget.OfMembership(invitationId), memberId, new RosterEditRequest("Karim", null, 3));

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.Conflict);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Put);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/joined/{invitationId}/roster/{memberId}");
    }

    [Fact]
    public async Task The_owner_reads_the_squad_of_his_team_and_takes_it_back()
    {
        // Arrange
        var teamId = _fixture.Create<Guid>();
        _server.Respond = request => request.Method == HttpMethod.Get
            ? StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new RosterView("football", true, []), Web))
            : new HttpResponseMessage(HttpStatusCode.NoContent);
        var client = Client();

        // Act
        var read = await client.GetRosterAsync(RosterTarget.OfTeam(teamId));
        var released = await client.ReleaseRosterAsync(teamId);

        // Assert
        read.Value!.Managed.Should().BeTrue();
        released.Succeeded.Should().BeTrue();
        _server.Requests.Select(request => request.Uri.AbsoluteUri).Should().OnlyContain(
            uri => uri == $"https://api.example.test/invitations/team/{teamId}/roster");
    }

    [Fact]
    public async Task Removing_a_player_sends_the_expected_version_in_the_query()
    {
        // Arrange
        var teamId = _fixture.Create<Guid>();
        var memberId = _fixture.Create<Guid>();
        _server.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var result = await Client().RemoveRosterMemberAsync(RosterTarget.OfTeam(teamId), memberId, 4);

        // Assert
        result.Succeeded.Should().BeTrue();
        _server.Requests.Should().ContainSingle().Subject.Uri.AbsoluteUri.Should().Be(
            $"https://api.example.test/invitations/team/{teamId}/roster/{memberId}?expectedVersion=4");
    }

    [Fact]
    public async Task Moving_a_match_of_a_joined_team_puts_the_version_and_reads_a_conflict()
    {
        // Arrange
        var invitationId = _fixture.Create<Guid>();
        var fixtureId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.Conflict, Problem(409, "conflict"));

        // Act
        var result = await Client().UpdateFixtureAsync(
            RosterTarget.OfMembership(invitationId), fixtureId, new FixtureEditRequest(Now, "Stade", 5, 2));

        // Assert
        result.Problem.Should().Be(InvitationProblem.Conflict);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Put);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/joined/{invitationId}/fixtures/{fixtureId}");
    }

    [Fact]
    public async Task The_owner_reads_the_calendar_of_his_team_and_takes_it_back()
    {
        // Arrange
        var teamId = _fixture.Create<Guid>();
        _server.Respond = request => request.Method == HttpMethod.Get
            ? StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new FixtureView(true, []), Web))
            : new HttpResponseMessage(HttpStatusCode.NoContent);
        var client = Client();

        // Act
        var read = await client.GetFixturesAsync(RosterTarget.OfTeam(teamId));
        var released = await client.ReleaseFixturesAsync(teamId);

        // Assert
        read.Value!.Managed.Should().BeTrue();
        released.Succeeded.Should().BeTrue();
        _server.Requests.Select(request => request.Uri.AbsoluteUri).Should().OnlyContain(
            uri => uri == $"https://api.example.test/invitations/team/{teamId}/fixtures");
    }

    [Fact]
    public async Task Peeking_at_the_squad_and_the_calendar_asks_the_server_not_to_manage_them()
    {
        // Arrange
        var teamId = _fixture.Create<Guid>();
        _server.Respond = request => StubHttpHandler.Json(
            HttpStatusCode.OK,
            request.Uri.AbsolutePath.EndsWith("/roster")
                ? JsonSerializer.Serialize(new RosterView("football", false, []), Web)
                : JsonSerializer.Serialize(new FixtureView(false, []), Web));
        var client = Client();

        // Act
        await client.GetRosterAsync(RosterTarget.OfTeam(teamId), peek: true);
        await client.GetFixturesAsync(RosterTarget.OfTeam(teamId), peek: true);

        // Assert
        _server.Requests.Select(request => request.Uri.AbsoluteUri).Should().Equal(
            $"https://api.example.test/invitations/team/{teamId}/roster?peek=true",
            $"https://api.example.test/invitations/team/{teamId}/fixtures?peek=true");
    }

    [Fact]
    public async Task The_public_page_of_a_match_is_published_read_and_turned_off_at_its_own_address()
    {
        // Arrange
        var matchId = _fixture.Create<Guid>();
        var page = new PublicMatch(
            Now, 60, SportCatalog.FootballCode, 5, "Stade", MatchStatus.Planned,
            new PublicTeam("Les Aigles", ["Karim"], null), null);
        _server.Respond = request => request.Method == HttpMethod.Delete
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : request.Method == HttpMethod.Put
                ? StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new PublicMatchPublished("https://api.example.test/m/abc", Now), Web))
                : StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new PublicMatchStatus(true, Now), Web));
        var client = Client();

        // Act
        var published = await client.PublishPublicMatchAsync(matchId, page);
        var renewed = await client.PublishPublicMatchAsync(matchId, page, renew: true);
        var status = await client.GetPublicMatchStatusAsync(matchId);
        var stopped = await client.StopPublicMatchAsync(matchId);

        // Assert
        published.Value!.Link.Should().Be("https://api.example.test/m/abc");
        renewed.Succeeded.Should().BeTrue();
        status.Value!.Active.Should().BeTrue();
        stopped.Succeeded.Should().BeTrue();
        _server.Requests.Select(request => request.Uri.PathAndQuery).Should().Equal(
            $"/public/match/{matchId}", $"/public/match/{matchId}?renew=true", $"/public/match/{matchId}", $"/public/match/{matchId}");
        _server.Requests.Select(request => request.Method).Should().Equal(
            HttpMethod.Put, HttpMethod.Put, HttpMethod.Get, HttpMethod.Delete);
    }
}
