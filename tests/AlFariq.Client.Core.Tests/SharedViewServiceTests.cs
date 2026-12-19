using System.Net;
using System.Text.Json;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Storage;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-067 : voir l'équipe rejointe, avec une copie gardée pour le hors ligne.</summary>
public sealed class SharedViewServiceTests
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

    private static TeamSnapshot Team(string name = "Les Aigles") => new(
        name,
        SportCatalog.FootballCode,
        "green",
        5,
        [new SharedMember("Sami", TeamRole.President, null)],
        [new SharedMatch(Now.AddDays(2), "Stade Nord", 5)]);

    private static string Problem(int status, string code) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["status"] = status, ["code"] = code });

    private static JoinedInvitation Joined(Guid id) =>
        new(id, InvitationTarget.Team, Guid.NewGuid(), "Les Aigles", null, null, TeamRole.Player, Now);

    private void ServerReturnsTeam(Guid id, string name = "Les Aigles") =>
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new SharedTeam(id, Team(name), Now), Web));

    [Fact]
    public async Task The_team_is_read_from_the_server_with_the_session_token()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsTeam(id);

        // Act
        var result = await Service().TeamAsync(id);

        // Assert
        result.Succeeded.Should().BeTrue();
        result.FromCache.Should().BeFalse();
        result.Value!.Team.Members.Single().Name.Should().Be("Sami");
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Get);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/joined/{id}/team");
        sent.Bearer.Should().Be("token");
    }

    [Fact]
    public async Task Without_network_the_last_copy_received_is_shown_and_marked_as_such()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsTeam(id, "Copie");
        await Service().TeamAsync(id);
        _server.Fail();

        // Act
        var result = await Service().TeamAsync(id);

        // Assert
        result.Succeeded.Should().BeTrue();
        result.FromCache.Should().BeTrue();
        result.Value!.Team.Name.Should().Be("Copie");
    }

    [Fact]
    public async Task Without_network_and_without_a_copy_the_problem_is_reported()
    {
        // Arrange
        _server.Fail();

        // Act
        var result = await Service().TeamAsync(_fixture.Create<Guid>());

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.Offline);
    }

    [Fact]
    public async Task A_newer_copy_replaces_the_older_one()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsTeam(id, "Avant");
        await Service().TeamAsync(id);
        ServerReturnsTeam(id, "Après");
        await Service().TeamAsync(id);
        _server.Fail();

        // Act
        var result = await Service().TeamAsync(id);

        // Assert
        result.Value!.Team.Name.Should().Be("Après");
    }

    [Fact]
    public async Task When_the_server_says_I_am_no_longer_a_member_the_copy_is_forgotten()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsTeam(id);
        await Service().TeamAsync(id);
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.NotFound, Problem(404, "not_found"));

        // Act
        var gone = await Service().TeamAsync(id);
        _server.Fail();
        var offline = await Service().TeamAsync(id);

        // Assert
        gone.Problem.Should().Be(InvitationProblem.NotFound);
        offline.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task An_unpublished_team_is_reported_and_nothing_is_kept()
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.NotFound, Problem(404, "not_published"));

        // Act
        var result = await Service().TeamAsync(_fixture.Create<Guid>());

        // Assert
        result.Problem.Should().Be(InvitationProblem.NotPublished);
    }

    [Fact]
    public async Task The_copy_belongs_to_the_account_and_another_account_does_not_see_it()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsTeam(id);
        await Service().TeamAsync(id);
        _account.Session = _account.Session! with { UserId = "user-2" };
        _server.Fail();

        // Act
        var result = await Service().TeamAsync(id);

        // Assert
        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task The_list_of_memberships_is_kept_for_offline_use()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new JoinedList([Joined(id)]), Web));
        await Service().JoinedAsync();
        _server.Fail();

        // Act
        var result = await Service().JoinedAsync();

        // Assert
        result.FromCache.Should().BeTrue();
        result.Value!.Items.Single().InvitationId.Should().Be(id);
    }

    [Fact]
    public async Task Leaving_calls_the_server_and_forgets_the_copy_and_the_list_entry()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        var other = _fixture.Create<Guid>();
        _server.Respond = request => request.Uri.AbsolutePath.EndsWith("/team")
            ? StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new SharedTeam(id, Team(), Now), Web))
            : StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new JoinedList([Joined(id), Joined(other)]), Web));
        await Service().TeamAsync(id);
        await Service().JoinedAsync();
        _server.Requests.Clear();
        _server.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var result = await Service().LeaveAsync(id);
        _server.Fail();
        var team = await Service().TeamAsync(id);
        var list = await Service().JoinedAsync();

        // Assert
        result.Succeeded.Should().BeTrue();
        _server.Requests.First().Method.Should().Be(HttpMethod.Delete);
        _server.Requests.First().Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/joined/{id}");
        team.Succeeded.Should().BeFalse();
        list.Value!.Items.Select(item => item.InvitationId).Should().Equal(other);
    }

    [Fact]
    public async Task A_failed_leave_keeps_the_copy()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        ServerReturnsTeam(id);
        await Service().TeamAsync(id);
        _server.Fail();

        // Act
        var result = await Service().LeaveAsync(id);
        var team = await Service().TeamAsync(id);

        // Assert
        result.Problem.Should().Be(InvitationProblem.Offline);
        team.FromCache.Should().BeTrue();
    }

    [Fact]
    public async Task Publishing_the_team_puts_the_snapshot_to_the_server()
    {
        // Arrange
        var teamId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, JsonSerializer.Serialize(new SnapshotPublished(Now), Web));

        // Act
        var result = await Client().PublishTeamAsync(teamId, Team());

        // Assert
        result.Value!.PublishedAt.Should().Be(Now);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Put);
        sent.Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/shared/team/{teamId}");
        sent.Body.Should().Contain("\"name\":\"Les Aigles\"").And.Contain("\"role\":\"President\"");
    }

    [Fact]
    public async Task Stopping_the_sharing_deletes_the_snapshot_on_the_server()
    {
        // Arrange
        var teamId = _fixture.Create<Guid>();
        _server.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var result = await Client().StopSharingTeamAsync(teamId);

        // Assert
        result.Succeeded.Should().BeTrue();
        _server.Requests.Single().Method.Should().Be(HttpMethod.Delete);
        _server.Requests.Single().Uri.AbsoluteUri.Should().Be($"https://api.example.test/invitations/shared/team/{teamId}");
    }
}
