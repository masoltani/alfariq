using AlFariq.Application;
using AlFariq.Domain;
using AlFariq.Domain.Players;

using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>Le choix d'une formation place les joueurs selon leurs notes de poste (US-049).</summary>
public sealed class LineupRatingsTests : IDisposable
{
    private const string Keeper = "football.goalkeeper";
    private const string Defender = "football.defender";
    private const string Midfielder = "football.midfielder";
    private const string Forward = "football.forward";

    private static readonly MatchInput Evening = new(new DateOnly(2026, 12, 2), new TimeOnly(20, 0), 5);

    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    public void Dispose() => _app.Dispose();

    private LineupService Lineups => _app.GetRequiredService<LineupService>();

    private async Task<Guid> NewMatchAsync() => (await _app.GetRequiredService<MatchService>().CreateAsync(Evening)).Id;

    private async Task<Guid> JoinAsync(Guid match, string name, TeamSide side, params PlayerPosition[] positions)
    {
        var player = (await _app.GetRequiredService<SquadService>().AddNewPlayerAsync(match, name)).Id;
        await _app.GetRequiredService<PlayerService>()
            .UpdateAsync(player, new PlayerInput(name, positions.FirstOrDefault()?.Code) { Positions = positions });
        await Lineups.AssignAsync(match, player, side);
        return player;
    }

    private async Task<TeamLineup> TeamAsync(Guid match, TeamSide side)
    {
        var lineup = await Lineups.GetAsync(match);
        return side == TeamSide.A ? lineup!.TeamA : lineup!.TeamB;
    }

    [Fact]
    public async Task Choosing_a_formation_places_each_player_where_their_rating_is_best()
    {
        // Arrange
        var match = await NewMatchAsync();
        var versatile = await JoinAsync(match, "Polyvalent", TeamSide.A, new PlayerPosition(Forward, 5), new PlayerPosition(Midfielder, 5));
        var midfielder = await JoinAsync(match, "Milieu", TeamSide.A, new PlayerPosition(Midfielder, 4), new PlayerPosition(Forward, 3));
        var keeper = await JoinAsync(match, "Gardien", TeamSide.A, new PlayerPosition(Keeper, 5));

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, "2-1-1");

        // Assert
        var team = await TeamAsync(match, TeamSide.A);
        team.Positions[versatile].Should().Be(Forward);
        team.Positions[midfielder].Should().Be(Midfielder);
        team.Positions[keeper].Should().Be(Keeper);
    }

    [Fact]
    public async Task A_field_player_is_never_put_in_goal_automatically()
    {
        // Arrange
        var match = await NewMatchAsync();
        var player = await JoinAsync(match, "Défenseur", TeamSide.A, new PlayerPosition(Defender, 5));

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, "2-1-1");

        // Assert
        var team = await TeamAsync(match, TeamSide.A);
        team.Positions[player].Should().Be(Defender);
        team.OnPitch.Values.Select(placed => placed.Id).Should().Equal(player);
    }

    [Fact]
    public async Task Ratings_of_another_sport_are_ignored()
    {
        // Arrange
        var match = await NewMatchAsync();
        var player = await JoinAsync(match, "Basketteur", TeamSide.A, new PlayerPosition("basketball.guard", 5));

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, "2-1-1");

        // Assert
        (await TeamAsync(match, TeamSide.A)).OnPitch.Should().BeEmpty();
    }

    [Fact]
    public async Task The_formation_of_one_team_does_not_move_the_other_team()
    {
        // Arrange
        var match = await NewMatchAsync();
        var home = await JoinAsync(match, "Domicile", TeamSide.A, new PlayerPosition(Forward, 4));
        var away = await JoinAsync(match, "Extérieur", TeamSide.B, new PlayerPosition(Forward, 4));
        await Lineups.SetFormationAsync(match, TeamSide.B, "2-1-1");

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, "1-2-1");

        // Assert
        (await TeamAsync(match, TeamSide.A)).Positions[home].Should().Be(Forward);
        (await TeamAsync(match, TeamSide.B)).Formation!.Code.Should().Be("2-1-1");
        (await TeamAsync(match, TeamSide.B)).Positions[away].Should().Be(Forward);
    }

    [Fact]
    public async Task Ratings_never_change_when_a_formation_is_chosen()
    {
        // Arrange
        var match = await NewMatchAsync();
        var player = await JoinAsync(match, "Sami", TeamSide.A, new(Defender, 5), new(Midfielder, 2));

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, "2-1-1");

        // Assert
        var stored = await _app.GetRequiredService<PlayerService>().FindAsync(player);
        stored!.Positions.Select(position => (position.Code, position.Rating))
            .Should().Equal((Defender, 5), (Midfielder, 2));
    }
}
