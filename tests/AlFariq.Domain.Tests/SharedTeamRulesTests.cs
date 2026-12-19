using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>US-067 : ce qu'un instantané d'équipe doit respecter pour être publié.</summary>
public class SharedTeamRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private static TeamSnapshot Valid() => new(
        "Les Aigles",
        SportCatalog.FootballCode,
        "green",
        5,
        [new SharedMember("Sami", TeamRole.President, "football.goalkeeper")],
        [new SharedMatch(Now, "Stade Nord", 5)]);

    [Fact]
    public void A_complete_team_is_valid()
    {
        // Arrange
        var snapshot = Valid();

        // Act
        var problem = SharedTeamRules.Validate(snapshot);

        // Assert
        problem.Should().BeNull();
    }

    [Fact]
    public void A_missing_snapshot_is_refused()
    {
        // Arrange
        TeamSnapshot? snapshot = null;

        // Act
        var problem = SharedTeamRules.Validate(snapshot);

        // Assert
        problem.Should().NotBeNull();
    }

    private static readonly TeamSnapshot[] InvalidTeams =
    [
        Valid() with { Name = "  " },
        Valid() with { Name = new string('a', Team.MaxNameLength + 1) },
        Valid() with { SportCode = "curling" },
        Valid() with { ColorCode = "pink-glitter" },
        Valid() with { PlayersPerSide = 0 },
        Valid() with { Members = [new SharedMember("", TeamRole.Player, null)] },
        Valid() with { Members = [new SharedMember("Sami", (TeamRole)99, null)] },
        Valid() with { Members = [new SharedMember("Sami", TeamRole.Player, "basketball.guard")] },
        Valid() with { Members = Enumerable.Range(0, SharedTeamRules.MaxMembers + 1)
            .Select(i => new SharedMember($"J{i}", TeamRole.Player, null)).ToList() },
        Valid() with { Matches = Enumerable.Range(0, SharedTeamRules.MaxMatches + 1)
            .Select(i => new SharedMatch(Now.AddDays(i), null, 5)).ToList() },
        Valid() with { Matches = [new SharedMatch(Now, new string('x', Match.MaxLocationLength + 1), 5)] },
        Valid() with { Matches = [new SharedMatch(Now, null, 0)] },
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public void An_invalid_team_is_refused(int index)
    {
        // Arrange
        var snapshot = InvalidTeams[index];

        // Act
        var problem = SharedTeamRules.Validate(snapshot);

        // Assert
        problem.Should().NotBeNull();
    }

    [Fact]
    public void Cleaning_trims_texts_drops_blank_places_and_sorts_matches_by_date()
    {
        // Arrange
        var snapshot = Valid() with
        {
            Name = "  Les Aigles ",
            Members = [new SharedMember("  Sami ", TeamRole.Player, null)],
            Matches = [new SharedMatch(Now.AddDays(2), "  ", 5), new SharedMatch(Now, " Stade ", 5)],
        };

        // Act
        var clean = SharedTeamRules.Clean(snapshot);

        // Assert
        clean.Name.Should().Be("Les Aigles");
        clean.Members.Single().Name.Should().Be("Sami");
        clean.Matches.Select(m => m.Location).Should().Equal("Stade", null);
    }
}
