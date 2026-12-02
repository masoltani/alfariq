using AlFariq.Application;
using AlFariq.Domain;
using AlFariq.Domain.Players;

using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>Formations recommandées pour une équipe ou pour deux équipes (US-066).</summary>
public sealed class FormationRankingTests : IDisposable
{
    private const string Keeper = "football.goalkeeper";
    private const string Defender = "football.defender";
    private const string Midfielder = "football.midfielder";

    private static readonly MatchInput Evening = new(new DateOnly(2026, 12, 2), new TimeOnly(20, 0), 5);

    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    public void Dispose() => _app.Dispose();

    private LineupService Lineups => _app.GetRequiredService<LineupService>();

    private async Task<Guid> NewMatchAsync() => (await _app.GetRequiredService<MatchService>().CreateAsync(Evening)).Id;

    private async Task JoinAsync(Guid match, string name, TeamSide side, params PlayerPosition[] positions)
    {
        var player = (await _app.GetRequiredService<SquadService>().AddNewPlayerAsync(match, name)).Id;
        await _app.GetRequiredService<PlayerService>()
            .UpdateAsync(player, new PlayerInput(name, positions.FirstOrDefault()?.Code) { Positions = positions });
        await Lineups.AssignAsync(match, player, side);
    }

    [Fact]
    public async Task A_single_team_gets_its_own_ranking_and_the_empty_team_gets_none()
    {
        // Arrange
        var match = await NewMatchAsync();
        await JoinAsync(match, "Gardien", TeamSide.A, new PlayerPosition(Keeper, 5));
        await JoinAsync(match, "Défenseur 1", TeamSide.A, new PlayerPosition(Defender, 5));
        await JoinAsync(match, "Défenseur 2", TeamSide.A, new PlayerPosition(Defender, 5));
        var lineup = (await Lineups.GetAsync(match))!;

        // Act
        var teamA = FormationRanker.Rank(lineup, TeamSide.A);
        var teamB = FormationRanker.Rank(lineup, TeamSide.B);

        // Assert
        teamA.Recommended!.Formation.Code.Should().Be("2-1-1");
        teamB.Recommended.Should().BeNull();
    }

    [Fact]
    public async Task Each_team_is_ranked_on_its_own_players()
    {
        // Arrange
        var match = await NewMatchAsync();
        await JoinAsync(match, "Gardien", TeamSide.A, new PlayerPosition(Keeper, 5));
        await JoinAsync(match, "Défenseur 1", TeamSide.A, new PlayerPosition(Defender, 5));
        await JoinAsync(match, "Défenseur 2", TeamSide.A, new PlayerPosition(Defender, 5));
        await JoinAsync(match, "Milieu 1", TeamSide.B, new PlayerPosition(Midfielder, 5));
        await JoinAsync(match, "Milieu 2", TeamSide.B, new PlayerPosition(Midfielder, 5));
        var lineup = (await Lineups.GetAsync(match))!;

        // Act
        var teamA = FormationRanker.Rank(lineup, TeamSide.A);
        var teamB = FormationRanker.Rank(lineup, TeamSide.B);

        // Assert
        teamA.Recommended!.Formation.Code.Should().Be("2-1-1");
        teamB.Recommended!.Formation.Code.Should().Be("2-2-1");
    }

    [Fact]
    public async Task Choosing_the_recommended_formation_places_the_team_and_leaves_the_other_one_alone()
    {
        // Arrange
        var match = await NewMatchAsync();
        await JoinAsync(match, "Gardien", TeamSide.A, new PlayerPosition(Keeper, 5));
        await JoinAsync(match, "Défenseur", TeamSide.A, new PlayerPosition(Defender, 5));
        await JoinAsync(match, "Milieu", TeamSide.B, new PlayerPosition(Midfielder, 5));
        var recommended = FormationRanker.Rank((await Lineups.GetAsync(match))!, TeamSide.A).Recommended!;

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, recommended.Formation.Code);

        // Assert
        var lineup = (await Lineups.GetAsync(match))!;
        lineup.TeamA.Formation!.Code.Should().Be(recommended.Formation.Code);
        lineup.TeamA.OnPitch.Should().HaveCount(2);
        lineup.TeamB.Formation.Should().BeNull();
        lineup.TeamB.OnPitch.Should().BeEmpty();
    }

    [Fact]
    public async Task The_ranking_follows_the_ratings()
    {
        // Arrange
        var match = await NewMatchAsync();
        await JoinAsync(match, "Milieu 1", TeamSide.A, new PlayerPosition(Midfielder, 5));
        await JoinAsync(match, "Milieu 2", TeamSide.A, new PlayerPosition(Midfielder, 5));
        var before = FormationRanker.Rank((await Lineups.GetAsync(match))!, TeamSide.A).Recommended!;
        var players = _app.GetRequiredService<PlayerService>();
        var second = (await players.ListAsync()).Single(player => player.Name == "Milieu 2");

        // Act
        await players.UpdateAsync(second.Id, new PlayerInput("Milieu 2", Defender) { Positions = [new PlayerPosition(Defender, 5)] });
        var after = FormationRanker.Rank((await Lineups.GetAsync(match))!, TeamSide.A).Recommended!;

        // Assert
        before.Formation.Code.Should().Be("2-2-1");
        after.Formation.Code.Should().NotBe(before.Formation.Code);
    }
}
