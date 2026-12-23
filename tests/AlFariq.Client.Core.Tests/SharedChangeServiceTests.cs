using System.Net;
using System.Text.Json;
using AlFariq.Application;
using AlFariq.Application.Invitations;
using AlFariq.Application.Sharing;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Sharing;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-070 (lot 4) : le propriétaire importe une partie des changements du serveur et ignore le reste.</summary>
public sealed class SharedChangeServiceTests : IDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Evening = new(2026, 12, 30, 20, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly FakeClock _clock = new();
    private readonly ServiceProvider _app;
    private readonly StubHttpHandler _server = new();
    private readonly FakeAccount _account = new();
    private readonly SharedLinkStore _links;
    private readonly SharedChangeService _service;
    private RosterView _roster = new("football", true, []);
    private FixtureView _calendar = new(true, []);

    public SharedChangeServiceTests()
    {
        _app = MatchTestHost.Create(_clock);
        _links = new SharedLinkStore(_app.GetRequiredService<Client.Core.Storage.IDocumentStore>(), _account);
        var client = new InvitationClient(
            new HttpClient(_server), new SyncOptions { ApiUrl = "https://api.example.test" }, _account);
        _server.Respond = request => StubHttpHandler.Json(
            HttpStatusCode.OK,
            request.Uri.AbsolutePath.EndsWith("/roster")
                ? JsonSerializer.Serialize(_roster, Web)
                : JsonSerializer.Serialize(_calendar, Web));
        _service = new SharedChangeService(
            client, _links, Teams, _app.GetRequiredService<PlayerService>(), _app.GetRequiredService<MatchService>(), _clock);
    }

    private TeamService Teams => _app.GetRequiredService<TeamService>();

    public void Dispose() => _app.Dispose();

    private async Task<Team> TeamWithAsync(params string[] names)
    {
        var team = await Teams.CreateAsync(new TeamInput("Les Aigles", SportCatalog.FootballCode, "green", 5));
        foreach (var name in names)
        {
            await Teams.AddNewPlayerAsync(team.Id, new PlayerInput(name));
        }

        return team;
    }

    private RosterMember Row(string name, int version = 1) =>
        new(_fixture.Create<Guid>(), name, TeamRole.Player, null, version, "Sami", Evening);

    [Fact]
    public async Task Looking_at_the_changes_reads_without_asking_the_server_to_manage_anything()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        _roster = new RosterView("football", true, [Row("Karim"), Row("Nabil")]);

        // Act
        var result = await _service.PendingAsync(team.Id);

        // Assert
        result.Value.Should().ContainSingle().Subject.Name.Should().Be("Nabil");
        _server.Requests.Should().OnlyContain(request => request.Method == HttpMethod.Get);
        _server.Requests.Should().OnlyContain(request => request.Uri.Query == "?peek=true");
    }

    [Fact]
    public async Task Importing_a_new_player_adds_him_to_the_team_and_he_is_no_longer_proposed()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        _roster = new RosterView("football", true, [Row("Karim"), Row("Nabil")]);
        var change = (await _service.PendingAsync(team.Id)).Value![0];

        // Act
        var applied = await _service.ApplyAsync(team.Id, [change.Key]);
        var after = await _service.PendingAsync(team.Id);

        // Assert
        applied.Applied.Should().Be(1);
        applied.Failed.Should().BeEmpty();
        (await Teams.GetDetailAsync(team.Id))!.Members.Select(player => player.Name).Contains("Nabil").Should().BeTrue();
        after.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Only_the_chosen_changes_are_imported()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        _roster = new RosterView("football", true, [Row("Karim"), Row("Nabil"), Row("Yanis")]);
        var changes = (await _service.PendingAsync(team.Id)).Value!;
        var nabil = changes.Single(change => change.Name == "Nabil");

        // Act
        await _service.ApplyAsync(team.Id, [nabil.Key]);
        var left = await _service.PendingAsync(team.Id);

        // Assert
        left.Value.Should().ContainSingle().Subject.Name.Should().Be("Yanis");
    }

    [Fact]
    public async Task Ignoring_a_change_hides_it_without_touching_the_team()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        _roster = new RosterView("football", true, [Row("Karim"), Row("Nabil")]);
        var change = (await _service.PendingAsync(team.Id)).Value![0];

        // Act
        await _service.IgnoreAsync(team.Id, [change.Key]);
        var after = await _service.PendingAsync(team.Id);

        // Assert
        after.Value.Should().BeEmpty();
        (await Teams.GetDetailAsync(team.Id))!.Members.Should().ContainSingle();
    }

    [Fact]
    public async Task Importing_a_rename_changes_the_name_of_the_local_player()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        var karim = Row("Karim");
        _roster = new RosterView("football", true, [karim]);
        await _service.PendingAsync(team.Id);
        _roster = new RosterView("football", true, [karim with { Name = "Karim B.", Version = 2 }]);
        var change = (await _service.PendingAsync(team.Id)).Value!.Single();

        // Act
        await _service.ApplyAsync(team.Id, [change.Key]);

        // Assert
        (await Teams.GetDetailAsync(team.Id))!.Members.Single().Name.Should().Be("Karim B.");
    }

    [Fact]
    public async Task Importing_a_new_match_creates_a_planned_match_of_the_team()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        _calendar = new FixtureView(true, [new TeamFixture(_fixture.Create<Guid>(), Evening, "Stade Nord", 7, 1, "Sami", Evening)]);
        var change = (await _service.PendingAsync(team.Id)).Value!.Single();

        // Act
        await _service.ApplyAsync(team.Id, [change.Key]);

        // Assert
        var match = (await Teams.GetDetailAsync(team.Id))!.Matches.Should().ContainSingle().Subject;
        match.StartsAt.Should().Be(Evening);
        match.Location.Should().Be("Stade Nord");
        match.PlayersPerSide.Should().Be(7);
        match.TeamId.Should().Be(team.Id);
        match.Mode.Should().Be(MatchMode.SingleTeam);
    }

    [Fact]
    public async Task Importing_a_removed_match_cancels_it()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        var slot = new TeamFixture(_fixture.Create<Guid>(), Evening, "Stade Nord", 5, 1, "Sami", Evening);
        _calendar = new FixtureView(true, [slot]);
        var add = (await _service.PendingAsync(team.Id)).Value!.Single();
        await _service.ApplyAsync(team.Id, [add.Key]);
        _calendar = new FixtureView(true, []);
        var removal = (await _service.PendingAsync(team.Id)).Value!.Single();

        // Act
        await _service.ApplyAsync(team.Id, [removal.Key]);

        // Assert
        removal.Kind.Should().Be(SharedChangeKind.FixtureRemoved);
        (await Teams.GetDetailAsync(team.Id))!.Matches.Single().Status.Should().Be(MatchStatus.Cancelled);
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_proposes_nothing_and_says_why()
    {
        // Arrange
        var team = await TeamWithAsync("Karim");
        _server.Fail();

        // Act
        var result = await _service.PendingAsync(team.Id);

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.Offline);
    }
}
