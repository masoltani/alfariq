using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>US-069 : les droits côté serveur reprennent ceux de l'US-025.</summary>
public class ServerTeamRulesTests
{
    [Theory]
    [InlineData(TeamRole.Player, true)]
    [InlineData(TeamRole.Organizer, true)]
    [InlineData(TeamRole.Coach, true)]
    [InlineData(TeamRole.President, false)]
    public void Only_the_president_role_can_not_be_assigned(TeamRole role, bool expected)
    {
        // Arrange

        // Act
        var assignable = ServerTeamRules.IsAssignable(role);

        // Assert
        assignable.Should().Be(expected);
    }

    [Theory]
    [InlineData(TeamRole.Player, false, false, false)]
    [InlineData(TeamRole.Organizer, true, false, false)]
    [InlineData(TeamRole.Coach, true, true, false)]
    [InlineData(TeamRole.President, true, true, true)]
    public void A_member_has_the_rights_of_his_role(TeamRole role, bool invite, bool squad, bool manage)
    {
        // Arrange

        // Act
        var access = ServerTeamRules.AccessOf(role);

        // Assert
        access.CanInvite.Should().Be(invite);
        access.CanEditSquad.Should().Be(squad);
        access.CanManageTeam.Should().Be(manage);
    }
}
