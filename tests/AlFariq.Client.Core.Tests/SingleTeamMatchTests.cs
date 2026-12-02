using AlFariq.Application;
using AlFariq.Domain;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>Match d'une seule équipe face à un adversaire sans joueurs (US-033).</summary>
public sealed class SingleTeamMatchTests : IDisposable
{
    private static readonly MatchInput Single =
        new(new DateOnly(2026, 12, 2), new TimeOnly(20, 0), 7, Mode: MatchMode.SingleTeam);

    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    public void Dispose() => _app.Dispose();

    private MatchService Matches => _app.GetRequiredService<MatchService>();

    private LineupService Lineups => _app.GetRequiredService<LineupService>();

    private ResultService Results => _app.GetRequiredService<ResultService>();

    private async Task<Guid> JoinAsync(Guid match, string name, TeamSide? side = TeamSide.A)
    {
        var player = (await _app.GetRequiredService<SquadService>().AddNewPlayerAsync(match, name)).Id;
        await Lineups.AssignAsync(match, player, side);
        return player;
    }

    [Fact]
    public async Task A_single_team_match_is_saved_with_its_mode_and_expects_one_team()
    {
        // Arrange & Act
        var created = await Matches.CreateAsync(Single);

        // Assert
        var stored = await Matches.FindAsync(created.Id);
        stored!.Mode.Should().Be(MatchMode.SingleTeam);
        stored.ExpectedPlayers.Should().Be(7);
    }

    [Fact]
    public async Task A_match_created_without_a_mode_has_two_teams()
    {
        // Arrange
        var input = Single with { Mode = MatchMode.TwoTeams };

        // Act
        var created = await Matches.CreateAsync(input);

        // Assert
        created.Mode.Should().Be(MatchMode.TwoTeams);
        created.ExpectedPlayers.Should().Be(14);
    }

    [Fact]
    public async Task The_opponent_has_a_name_a_colour_and_no_composed_team()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;

        // Act
        await Lineups.SetTeamAsync(match, TeamSide.B, "Les Rivaux", "red");

        // Assert
        var lineup = (await Lineups.GetAsync(match))!;
        lineup.TeamB.Name.Should().Be("Les Rivaux");
        lineup.TeamB.ColorCode.Should().Be("red");
        lineup.TeamB.IsOpponent.Should().BeTrue();
        lineup.Teams.Select(team => team.Side).Should().Equal(TeamSide.A);
    }

    [Fact]
    public async Task Without_a_name_the_opponent_is_still_flagged_so_it_can_be_called_opponent()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;

        // Act
        var lineup = (await Lineups.GetAsync(match))!;

        // Assert
        lineup.TeamB.Name.Should().BeNull();
        lineup.TeamB.IsOpponent.Should().BeTrue();
        lineup.TeamA.IsOpponent.Should().BeFalse();
    }

    [Fact]
    public async Task A_two_team_match_keeps_both_teams_and_no_opponent()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single with { Mode = MatchMode.TwoTeams })).Id;

        // Act
        var lineup = (await Lineups.GetAsync(match))!;

        // Assert
        lineup.Teams.Select(team => team.Side).Should().Equal(TeamSide.A, TeamSide.B);
        lineup.TeamB.IsOpponent.Should().BeFalse();
    }

    [Fact]
    public async Task A_player_can_join_team_A_but_not_the_opponent()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        var player = await JoinAsync(match, "Sami");

        // Act
        var toOpponent = () => Lineups.AssignAsync(match, player, TeamSide.B);

        // Assert
        await toOpponent.Should().ThrowAsync<InvalidOperationException>();
        (await Lineups.GetAsync(match))!.TeamA.Players.Should().ContainSingle();
    }

    [Fact]
    public async Task A_proposed_split_cannot_put_players_in_the_opponent()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        var player = await JoinAsync(match, "Sami", side: null);
        var sides = new Dictionary<Guid, TeamSide> { [player] = TeamSide.B };

        // Act
        var apply = () => Lineups.ApplyAsync(match, sides);

        // Assert
        await apply.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task The_opponent_has_no_formation()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single with { PlayersPerSide = 5 })).Id;

        // Act
        var setFormation = () => Lineups.SetFormationAsync(match, TeamSide.B, "2-1-1");

        // Assert
        await setFormation.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task The_own_team_can_have_a_formation_in_a_single_team_match()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single with { PlayersPerSide = 5 })).Id;
        await JoinAsync(match, "Sami");

        // Act
        await Lineups.SetFormationAsync(match, TeamSide.A, "2-1-1");

        // Assert
        (await Lineups.GetAsync(match))!.TeamA.Formation!.Code.Should().Be("2-1-1");
    }

    [Fact]
    public async Task Switching_to_a_single_team_is_refused_while_team_B_has_players()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single with { Mode = MatchMode.TwoTeams })).Id;
        await JoinAsync(match, "Zoé", TeamSide.B);

        // Act
        var switchMode = () => Matches.UpdateAsync(match, Single);

        // Assert
        await switchMode.Should().ThrowAsync<InvalidOperationException>();
        (await Matches.FindAsync(match))!.Mode.Should().Be(MatchMode.TwoTeams);
    }

    [Fact]
    public async Task Switching_to_a_single_team_works_once_team_B_is_empty()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single with { Mode = MatchMode.TwoTeams })).Id;
        var player = await JoinAsync(match, "Zoé", TeamSide.B);
        await Lineups.AssignAsync(match, player, null);

        // Act
        var updated = await Matches.UpdateAsync(match, Single);

        // Assert
        updated.Mode.Should().Be(MatchMode.SingleTeam);
    }

    [Fact]
    public async Task Switching_back_to_two_teams_is_always_possible()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        await JoinAsync(match, "Sami");

        var sami = (await Lineups.GetAsync(match))!.TeamA.Players[0].Id;

        // Act
        var updated = await Matches.UpdateAsync(match, Single with { Mode = MatchMode.TwoTeams });
        var moveToB = () => Lineups.AssignAsync(match, sami, TeamSide.B);

        // Assert
        updated.Mode.Should().Be(MatchMode.TwoTeams);
        await moveToB.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Duplicating_keeps_the_mode_but_not_the_opponent_name()
    {
        // Arrange
        var source = (await Matches.CreateAsync(Single)).Id;
        await Lineups.SetTeamAsync(source, TeamSide.B, "Les Rivaux", "red");

        // Act
        var input = await Matches.GetDuplicateInputAsync(source);
        var copy = await Matches.CreateAsync(input!, duplicatedFrom: source);

        // Assert
        copy.Mode.Should().Be(MatchMode.SingleTeam);
        (await Lineups.GetAsync(copy.Id))!.TeamB.Name.Should().BeNull();
    }

    [Fact]
    public async Task The_score_of_both_sides_is_saved_and_decides_the_winner()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        var scorer = await JoinAsync(match, "Sami");

        // Act
        await Results.SaveAsync(match, new ResultInput(3, 1, [new PlayerTally(scorer, 3, 0)]));

        // Assert
        var sheet = (await Results.GetAsync(match))!;
        sheet.Score!.A.Should().Be(3);
        sheet.Score.B.Should().Be(1);
        sheet.Score.Winner.Should().Be(TeamSide.A);
    }

    [Fact]
    public async Task An_own_goal_of_my_player_counts_for_the_opponent()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        var player = await JoinAsync(match, "Sami");
        await Results.AddEventAsync(match, new EventInput(MatchEventType.OwnGoal, player));

        // Act
        var sheet = (await Results.GetAsync(match))!;

        // Assert
        sheet.GoalsCredited(TeamSide.B).Should().Be(1);
        sheet.GoalsCredited(TeamSide.A).Should().Be(0);
    }

    [Fact]
    public async Task Events_are_refused_for_a_player_who_is_not_in_my_team()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        var outsider = await JoinAsync(match, "Zoé", side: null);

        // Act
        var add = () => Results.AddEventAsync(match, new EventInput(MatchEventType.Goal, outsider));

        // Assert
        await add.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task My_players_win_or_lose_according_to_the_score_in_the_statistics()
    {
        // Arrange
        var won = (await Matches.CreateAsync(Single)).Id;
        var lost = (await Matches.CreateAsync(Single with { Date = new DateOnly(2026, 12, 3) })).Id;
        var sami = await JoinAsync(won, "Sami");
        await _app.GetRequiredService<SquadService>().SetSelectedAsync(lost, sami, selected: true);
        await Lineups.AssignAsync(lost, sami, TeamSide.A);
        await Results.SaveAsync(won, new ResultInput(2, 0));
        await Results.SaveAsync(lost, new ResultInput(0, 1));

        // Act
        var history = await _app.GetRequiredService<StatisticsService>().GetAsync();
        var stats = StatsCalculator.Compute(history.Matches, new StatsPeriod(), TimeZoneInfo.Utc).For(sami);

        // Assert
        stats.Played.Should().Be(2);
        stats.Wins.Should().Be(1);
        stats.Losses.Should().Be(1);
    }

    [Fact]
    public async Task The_share_card_lists_only_my_team()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        await JoinAsync(match, "Sami");
        var lineup = (await Lineups.GetAsync(match))!;
        var labels = new LineupCardLabels(
            "Titre", "Détails", (side, name) => name ?? side.ToString(), code => code, code => code,
            "Remplaçants", "Autres", "Non assignés", "Joueurs", "Aucun joueur");

        // Act
        var card = LineupCardBuilder.Build(lineup, labels);

        // Assert
        card.Teams.Should().ContainSingle();
    }

    [Fact]
    public async Task The_mode_and_the_opponent_survive_a_backup()
    {
        // Arrange
        var match = (await Matches.CreateAsync(Single)).Id;
        await Lineups.SetTeamAsync(match, TeamSide.B, "Les Rivaux", "red");
        var file = await _app.GetRequiredService<BackupService>().ExportAsync();
        using var other = MatchTestHost.Create(new FakeClock());

        // Act
        var content = BackupCodec.Read(file.Content).Content!;
        await other.GetRequiredService<BackupService>().ImportAsync(content, ImportMode.Replace);

        // Assert
        var lineup = (await other.GetRequiredService<LineupService>().GetAsync(match))!;
        lineup.Match.Mode.Should().Be(MatchMode.SingleTeam);
        lineup.TeamB.Name.Should().Be("Les Rivaux");
    }
}
