using AlFariq.Application;
using AlFariq.Domain;
using AlFariq.Domain.Players;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-067 : ce qu'une équipe montre à ses membres.</summary>
public sealed class TeamSnapshotBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();

    private static Team NewTeam(string sport = SportCatalog.FootballCode) =>
        new() { Name = "Les Aigles", SportCode = sport, ColorCode = "green", PlayersPerSide = 5 };

    private static TeamDetail Detail(
        Team team, IReadOnlyList<Player> players, IReadOnlyDictionary<Guid, TeamRole> roles, params Match[] matches) =>
        new(team, players, matches, roles, new TeamAccess(true, TeamRole.President), null);

    private Match NewMatch(DateTimeOffset startsAt, MatchStatus status = MatchStatus.Planned, string? location = null) =>
        new() { StartsAt = startsAt, Status = status, Location = location, PlayersPerSide = 5 };

    [Fact]
    public void The_snapshot_carries_names_roles_and_the_main_position_but_nothing_private()
    {
        // Arrange
        var goalkeeper = new Player { Name = "Sami", Level = 5 };
        goalkeeper.SetPositions([new PlayerPosition("football.goalkeeper", 4)]);
        var plain = new Player { Name = "Karim" };
        var roles = new Dictionary<Guid, TeamRole>
        {
            [goalkeeper.Id] = TeamRole.President,
            [plain.Id] = TeamRole.Coach,
        };

        // Act
        var snapshot = TeamSnapshotBuilder.Build(Detail(NewTeam(), [goalkeeper, plain], roles), Now);

        // Assert
        snapshot.Name.Should().Be("Les Aigles");
        snapshot.PlayersPerSide.Should().Be(5);
        snapshot.Members.Should().Equal(
            new SharedMember("Sami", TeamRole.President, "football.goalkeeper"),
            new SharedMember("Karim", TeamRole.Coach, null));
    }

    [Fact]
    public void A_player_without_a_role_row_is_a_simple_player()
    {
        // Arrange
        var player = new Player { Name = _fixture.Create<string>()[..6] };

        // Act
        var snapshot = TeamSnapshotBuilder.Build(Detail(NewTeam(), [player], new Dictionary<Guid, TeamRole>()), Now);

        // Assert
        snapshot.Members.Single().Role.Should().Be(TeamRole.Player);
    }

    [Fact]
    public void A_position_from_another_sport_is_left_out_so_the_snapshot_stays_valid()
    {
        // Arrange
        var player = new Player { Name = "Sami" };
        player.SetPositions([new PlayerPosition("basketball.guard"), new PlayerPosition("football.striker")]);
        var team = NewTeam();

        // Act
        var snapshot = TeamSnapshotBuilder.Build(Detail(team, [player], new Dictionary<Guid, TeamRole>()), Now);

        // Assert
        snapshot.Members.Single().PositionCode.Should().Be("football.striker");
        SharedTeamRules.Validate(snapshot).Should().BeNull();
    }

    [Fact]
    public void Only_planned_matches_that_are_not_over_are_shown_soonest_first()
    {
        // Arrange
        var later = NewMatch(Now.AddDays(5), location: "  Stade Sud ");
        var sooner = NewMatch(Now.AddDays(1));
        var finished = NewMatch(Now.AddDays(-3), MatchStatus.Finished);
        var cancelled = NewMatch(Now.AddDays(2), MatchStatus.Cancelled);
        var overButPlanned = NewMatch(Now.AddDays(-1));

        // Act
        var snapshot = TeamSnapshotBuilder.Build(
            Detail(NewTeam(), [], new Dictionary<Guid, TeamRole>(), later, finished, cancelled, sooner, overButPlanned), Now);

        // Assert
        snapshot.Matches.Select(m => m.StartsAt).Should().Equal(sooner.StartsAt, later.StartsAt);
        snapshot.Matches[1].Location.Should().Be("Stade Sud");
    }

    [Fact]
    public void A_full_realistic_team_passes_the_server_rules()
    {
        // Arrange
        var players = Enumerable.Range(0, 12).Select(i => new Player { Name = $"Joueur {i}" }).ToList();
        var roles = players.ToDictionary(p => p.Id, _ => TeamRole.Player);

        // Act
        var snapshot = TeamSnapshotBuilder.Build(
            Detail(NewTeam(), players, roles, NewMatch(Now.AddDays(2), location: "Stade")), Now);

        // Assert
        SharedTeamRules.Validate(snapshot).Should().BeNull();
    }
}
