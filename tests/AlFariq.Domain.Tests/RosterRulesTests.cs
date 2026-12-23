using AlFariq.Domain;

using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>US-070 (lot 2) : qui modifie l'effectif, et ce qu'une modification doit respecter.</summary>
public class RosterRulesTests
{
    [Theory]
    [InlineData(TeamRole.President, true)]
    [InlineData(TeamRole.Coach, true)]
    [InlineData(TeamRole.Organizer, true)]
    [InlineData(TeamRole.Player, false)]
    public void Only_the_president_the_coach_and_the_organizer_edit_the_squad(TeamRole role, bool expected)
    {
        // Arrange
        // (le rôle est la seule donnée)

        // Act
        var allowed = ServerTeamRules.CanEditRoster(role);

        // Assert
        allowed.Should().Be(expected);
    }

    [Fact]
    public void A_name_and_a_position_of_the_sport_are_accepted()
    {
        // Arrange
        var position = SportCatalog.Find(SportCatalog.FootballCode)!.PositionCodes[0];

        // Act
        var problem = RosterRules.Validate(SportCatalog.FootballCode, new RosterEditRequest("Karim", position));

        // Assert
        problem.Should().BeNull();
    }

    [Fact]
    public void A_name_that_is_too_long_is_refused()
    {
        // Arrange
        var request = new RosterEditRequest(new string('a', Player.MaxNameLength + 1), null);

        // Act
        var problem = RosterRules.Validate(SportCatalog.FootballCode, request);

        // Assert
        problem.Should().NotBeNull();
    }

    [Fact]
    public void A_missing_request_is_refused()
    {
        // Arrange
        RosterEditRequest? request = null;

        // Act
        var problem = RosterRules.Validate(SportCatalog.FootballCode, request);

        // Assert
        problem.Should().NotBeNull();
    }
}
