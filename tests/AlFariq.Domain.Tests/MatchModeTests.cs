using System.Text.Json;
using AlFariq.Domain;
using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>Match d'une seule équipe et choix des modes proposés (US-033).</summary>
public sealed class MatchModeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void A_new_match_has_two_teams()
    {
        // Arrange & Act
        var match = new Match { PlayersPerSide = 7 };

        // Assert
        match.Mode.Should().Be(MatchMode.TwoTeams);
        match.IsSingleTeam.Should().BeFalse();
        match.ExpectedPlayers.Should().Be(14);
    }

    [Fact]
    public void A_single_team_match_expects_one_team_of_players()
    {
        // Arrange
        var match = new Match { PlayersPerSide = 7, Mode = MatchMode.SingleTeam };

        // Act
        var expected = match.ExpectedPlayers;

        // Assert
        expected.Should().Be(7);
    }

    [Fact]
    public void The_mode_is_saved_as_text()
    {
        // Arrange
        var match = new Match { Mode = MatchMode.SingleTeam };

        // Act
        var json = JsonSerializer.Serialize(match, Web);

        // Assert
        json.Should().Contain("\"mode\":\"SingleTeam\"");
        JsonSerializer.Deserialize<Match>(json, Web)!.Mode.Should().Be(MatchMode.SingleTeam);
    }

    [Fact]
    public void A_match_saved_without_a_mode_has_two_teams()
    {
        // Arrange
        const string old = "{\"sportCode\":\"football\",\"playersPerSide\":5}";

        // Act
        var match = JsonSerializer.Deserialize<Match>(old, Web)!;

        // Assert
        match.Mode.Should().Be(MatchMode.TwoTeams);
    }

    [Theory]
    [InlineData(MatchModeChoice.Both, MatchMode.TwoTeams)]
    [InlineData(MatchModeChoice.TwoTeams, MatchMode.TwoTeams)]
    [InlineData(MatchModeChoice.SingleTeam, MatchMode.SingleTeam)]
    public void A_new_match_starts_in_the_allowed_mode(MatchModeChoice choice, MatchMode expected)
    {
        // Arrange & Act
        var mode = MatchModes.DefaultFor(choice);

        // Assert
        mode.Should().Be(expected);
    }

    [Fact]
    public void Both_modes_are_offered_by_default()
    {
        // Arrange & Act
        var offered = MatchModes.Offered(MatchModeChoice.Both);

        // Assert
        offered.Should().Equal(MatchMode.TwoTeams, MatchMode.SingleTeam);
    }

    [Fact]
    public void A_single_allowed_mode_is_the_only_one_offered_for_a_new_match()
    {
        // Arrange & Act
        var offered = MatchModes.Offered(MatchModeChoice.SingleTeam);

        // Assert
        offered.Should().Equal(MatchMode.SingleTeam);
    }

    [Fact]
    public void The_mode_of_an_existing_match_stays_offered_even_if_not_allowed()
    {
        // Arrange & Act
        var offered = MatchModes.Offered(MatchModeChoice.SingleTeam, MatchMode.TwoTeams);

        // Assert
        offered.Should().BeEquivalentTo([MatchMode.SingleTeam, MatchMode.TwoTeams]);
    }

    [Theory]
    [InlineData(null, MatchModeChoice.Both)]
    [InlineData("both", MatchModeChoice.Both)]
    [InlineData("two", MatchModeChoice.TwoTeams)]
    [InlineData("single", MatchModeChoice.SingleTeam)]
    [InlineData("unknown", MatchModeChoice.Both)]
    public void A_stored_setting_is_read_and_unknown_values_offer_both(string? key, MatchModeChoice expected)
    {
        // Arrange & Act
        var choice = MatchModes.ParseChoice(key);

        // Assert
        choice.Should().Be(expected);
    }

    [Theory]
    [InlineData(MatchModeChoice.Both)]
    [InlineData(MatchModeChoice.TwoTeams)]
    [InlineData(MatchModeChoice.SingleTeam)]
    public void A_setting_survives_its_key(MatchModeChoice choice)
    {
        // Arrange & Act
        var read = MatchModes.ParseChoice(MatchModes.ToKey(choice));

        // Assert
        read.Should().Be(choice);
    }
}
