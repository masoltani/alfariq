using AlFariq.Application;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-034 : mes équipes et leur effectif.</summary>
public sealed class TeamServiceTests : IDisposable
{
    private static readonly MatchInput Evening = new(new DateOnly(2026, 12, 2), new TimeOnly(20, 0), 5);

    private readonly Fixture _fixture = new();
    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    private TeamService Teams => _app.GetRequiredService<TeamService>();

    private PlayerService Players => _app.GetRequiredService<PlayerService>();

    private TeamInput NewTeam(string? name = null, string color = "green") =>
        new(name ?? _fixture.Create<string>()[..8], SportCatalog.FootballCode, color, 5);

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task The_first_team_is_the_main_one_and_the_next_ones_are_not()
    {
        // Arrange
        var first = await Teams.CreateAsync(NewTeam());

        // Act
        var second = await Teams.CreateAsync(NewTeam());

        // Assert
        first.IsMain.Should().BeTrue();
        second.IsMain.Should().BeFalse();
    }

    [Fact]
    public async Task A_name_already_taken_by_an_active_team_only_warns()
    {
        // Arrange
        var name = _fixture.Create<string>()[..8];
        await Teams.CreateAsync(NewTeam(name));
        var teams = await Teams.ListAsync();

        // Act
        var twin = await Teams.CreateAsync(NewTeam("  " + name.ToUpperInvariant() + " "));

        // Assert
        TeamService.HasSameName(teams, name).Should().BeTrue();
        TeamService.HasSameName(teams, name, exceptId: teams[0].Id).Should().BeFalse();
        twin.Name.Should().Be(name.ToUpperInvariant());
    }

    [Fact]
    public async Task Choosing_a_main_team_removes_the_flag_from_the_previous_one()
    {
        // Arrange
        var first = await Teams.CreateAsync(NewTeam());
        var second = await Teams.CreateAsync(NewTeam());

        // Act
        await Teams.SetMainAsync(second.Id);

        // Assert
        var teams = await Teams.ListAsync();
        teams.Should().ContainSingle(team => team.IsMain).Which.Id.Should().Be(second.Id);
        teams[0].Id.Should().Be(second.Id);
        (await Teams.FindAsync(first.Id))!.IsMain.Should().BeFalse();
    }

    [Fact]
    public async Task An_archived_team_is_not_main_cannot_become_main_and_is_not_offered()
    {
        // Arrange
        var team = await Teams.CreateAsync(NewTeam());

        // Act
        var archived = await Teams.ArchiveAsync(team.Id);
        Func<Task> makeMain = () => Teams.SetMainAsync(team.Id);

        // Assert
        archived.IsArchived.Should().BeTrue();
        archived.IsMain.Should().BeFalse();
        await makeMain.Should().ThrowAsync<InvalidOperationException>();
        (await Teams.ListSelectableAsync()).Should().BeEmpty();
        (await Teams.ListAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task The_squad_follows_the_chosen_players_and_removing_one_keeps_him_in_the_directory()
    {
        // Arrange
        var team = await Teams.CreateAsync(NewTeam());
        var ali = await Players.AddAsync(new PlayerInput("Ali"));
        var karim = await Players.AddAsync(new PlayerInput("Karim"));
        await Teams.SetMembersAsync(team.Id, [ali.Id, karim.Id]);

        // Act
        await Teams.SetMembersAsync(team.Id, [karim.Id, karim.Id, _fixture.Create<Guid>()]);

        // Assert
        var detail = (await Teams.GetDetailAsync(team.Id))!;
        detail.Members.Select(player => player.Name).Should().Equal("Karim");
        (await Players.ListAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task A_player_can_be_in_several_teams()
    {
        // Arrange
        var first = await Teams.CreateAsync(NewTeam());
        var second = await Teams.CreateAsync(NewTeam());
        var ali = await Players.AddAsync(new PlayerInput("Ali"));

        // Act
        await Teams.SetMembersAsync(first.Id, [ali.Id]);
        await Teams.SetMembersAsync(second.Id, [ali.Id]);

        // Assert
        var counts = await Teams.CountMembersAsync();
        counts[first.Id].Should().Be(1);
        counts[second.Id].Should().Be(1);
    }

    [Fact]
    public async Task A_new_player_joins_the_directory_and_the_squad()
    {
        // Arrange
        var team = await Teams.CreateAsync(NewTeam());

        // Act
        var added = await Teams.AddNewPlayerAsync(team.Id, new PlayerInput("Sami"));

        // Assert
        (await Teams.GetDetailAsync(team.Id))!.Members.Should().ContainSingle().Which.Id.Should().Be(added.Id);
        (await Players.FindAsync(added.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task A_team_with_a_match_cannot_be_deleted_but_one_without_can()
    {
        // Arrange
        var used = await Teams.CreateAsync(NewTeam());
        var unused = await Teams.CreateAsync(NewTeam());
        var ali = await Players.AddAsync(new PlayerInput("Ali"));
        await Teams.SetMembersAsync(unused.Id, [ali.Id]);
        await _app.GetRequiredService<MatchService>().CreateAsync(Evening with { TeamId = used.Id });

        // Act
        Func<Task> deleteUsed = () => Teams.DeleteAsync(used.Id);
        var deleted = await Teams.DeleteAsync(unused.Id);

        // Assert
        await deleteUsed.Should().ThrowAsync<InvalidOperationException>();
        deleted.Should().BeTrue();
        (await Teams.ListAsync()).Should().ContainSingle().Which.Id.Should().Be(used.Id);
        (await Players.ListAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_match_keeps_the_name_and_colour_of_the_team_as_they_were()
    {
        // Arrange
        var team = await Teams.CreateAsync(NewTeam("Les Aigles", "red"));
        var matches = _app.GetRequiredService<MatchService>();
        var match = await matches.CreateAsync(Evening with { TeamId = team.Id });
        await Teams.ApplyToMatchAsync(match.Id, team.Id);

        // Act
        await Teams.UpdateAsync(team.Id, NewTeam("Les Faucons", "black"));

        // Assert
        var lineup = (await _app.GetRequiredService<LineupService>().GetAsync(match.Id))!;
        lineup.TeamA.Name.Should().Be("Les Aigles");
        lineup.TeamA.ColorCode.Should().Be("red");
        (await matches.FindAsync(match.Id))!.TeamId.Should().Be(team.Id);
    }

    [Theory]
    [InlineData("", "green", 5)]
    [InlineData("Les Aigles", "pink", 5)]
    [InlineData("Les Aigles", "green", 0)]
    public async Task An_invalid_team_is_refused(string name, string color, int format)
    {
        // Act
        Func<Task> create = () => Teams.CreateAsync(new TeamInput(name, SportCatalog.FootballCode, color, format));

        // Assert
        await create.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Duplicating_a_match_keeps_its_team()
    {
        // Arrange
        var team = await Teams.CreateAsync(NewTeam());
        var matches = _app.GetRequiredService<MatchService>();
        var source = await matches.CreateAsync(Evening with { TeamId = team.Id });

        // Act
        var input = await matches.GetDuplicateInputAsync(source.Id);

        // Assert
        input!.TeamId.Should().Be(team.Id);
    }
}
