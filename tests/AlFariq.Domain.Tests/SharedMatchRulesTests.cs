using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>US-068 : ce que la copie d'un match doit respecter pour être publiée.</summary>
public class SharedMatchRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private static MatchSnapshot Valid() => new(
        Now.AddDays(2), 60, SportCatalog.FootballCode, 5, false, "Stade Nord", MatchStatus.Planned, ["Karim", "Sami"]);

    private static readonly MatchSnapshot[] InvalidMatches =
    [
        Valid() with { SportCode = "curling" },
        Valid() with { PlayersPerSide = 0 },
        Valid() with { PlayersPerSide = Match.MaxPlayersPerSide + 1 },
        Valid() with { DurationMinutes = 1 },
        Valid() with { DurationMinutes = Match.MaxDurationMinutes + 1 },
        Valid() with { Status = (MatchStatus)42 },
        Valid() with { Location = new string('x', Match.MaxLocationLength + 1) },
        Valid() with { Players = [" "] },
        Valid() with { Players = [new string('a', Player.MaxNameLength + 1)] },
        Valid() with { Players = Enumerable.Range(0, SharedMatchRules.MaxPlayers + 1).Select(i => $"J{i}").ToList() },
    ];

    [Fact]
    public void A_complete_match_is_valid()
    {
        // Arrange
        var snapshot = Valid();

        // Act
        var problem = SharedMatchRules.Validate(snapshot);

        // Assert
        problem.Should().BeNull();
    }

    [Fact]
    public void A_missing_match_is_refused()
    {
        // Arrange
        MatchSnapshot? snapshot = null;

        // Act
        var problem = SharedMatchRules.Validate(snapshot);

        // Assert
        problem.Should().NotBeNull();
    }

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
    public void An_invalid_match_is_refused(int index)
    {
        // Arrange
        var snapshot = InvalidMatches[index];

        // Act
        var problem = SharedMatchRules.Validate(snapshot);

        // Assert
        problem.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false, 5, 3, 7)]
    [InlineData(true, 5, 3, 2)]
    [InlineData(false, 5, 12, 0)]
    public void Places_left_never_go_below_zero(bool singleTeam, int perSide, int registered, int expectedLeft)
    {
        // Arrange
        var snapshot = Valid() with
        {
            SingleTeam = singleTeam,
            PlayersPerSide = perSide,
            Players = Enumerable.Range(0, registered).Select(i => $"J{i}").ToList(),
        };

        // Act
        var left = snapshot.PlacesLeft;

        // Assert
        left.Should().Be(expectedLeft);
        snapshot.Expected.Should().Be((singleTeam ? 1 : 2) * perSide);
    }

    [Fact]
    public void Cleaning_trims_the_place_and_the_names()
    {
        // Arrange
        var snapshot = Valid() with { Location = "  ", Players = [" Sami "] };

        // Act
        var clean = SharedMatchRules.Clean(snapshot);

        // Assert
        clean.Location.Should().BeNull();
        clean.Players.Should().Equal("Sami");
    }
}
