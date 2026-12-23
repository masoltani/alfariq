using AlFariq.Application;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-030 : ce que l'appli met dans la page publique d'un match, et rien de plus.</summary>
public sealed class PublicMatchBuilderTests : IDisposable
{
    private readonly Fixture _fixture = new();
    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    public void Dispose() => _app.Dispose();

    private async Task<Guid> MatchWithPlayersAsync(params string[] names)
    {
        var match = await _app.GetRequiredService<MatchService>().CreateAsync(
            new MatchInput(new DateOnly(2026, 12, 24), new TimeOnly(20, 0), 5, Location: " Stade Nord "));
        var squad = _app.GetRequiredService<SquadService>();
        foreach (var name in names)
        {
            var player = await squad.AddNewPlayerAsync(match.Id, name);
            await _app.GetRequiredService<LineupService>().AssignAsync(match.Id, player.Id, TeamSide.A);
        }

        return match.Id;
    }

    [Fact]
    public async Task The_page_carries_the_team_name_the_players_and_the_place_only()
    {
        // Arrange
        var matchId = await MatchWithPlayersAsync("Karim", "Sami");
        var sheet = (await _app.GetRequiredService<ResultService>().GetAsync(matchId))!;

        // Act
        var page = TeamSnapshotBuilder.BuildPublic(sheet, "Équipe A", "Équipe B");

        // Assert
        page.Location.Should().Be("Stade Nord");
        page.TeamA.Name.Should().Be("Équipe A");
        page.TeamA.Players.Order().ToList().Should().Equal("Karim", "Sami");
        page.TeamA.Score.Should().BeNull();
        page.TeamB!.Players.Should().BeEmpty();
        PublicMatchRules.Validate(page).Should().BeNull();
    }

    [Fact]
    public async Task A_one_team_match_has_no_opponent_on_the_page()
    {
        // Arrange
        var matchId = await MatchWithPlayersAsync("Karim");
        var matches = _app.GetRequiredService<MatchService>();
        var input = (await matches.GetInputAsync(matchId))! with { Mode = MatchMode.SingleTeam };
        await matches.UpdateAsync(matchId, input);
        var sheet = (await _app.GetRequiredService<ResultService>().GetAsync(matchId))!;

        // Act
        var page = TeamSnapshotBuilder.BuildPublic(sheet, "Équipe A", "Équipe B");

        // Assert
        page.TeamB.Should().BeNull();
    }
}
