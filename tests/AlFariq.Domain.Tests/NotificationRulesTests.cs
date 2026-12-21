using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>US-031 : à qui s'adresse une notification et où elle mène.</summary>
public class NotificationRulesTests
{
    private static AppNotification Make(NotificationType type, InvitationTarget target, Guid? invitation) => new(
        Guid.NewGuid(), type, target, Guid.Parse("11111111-1111-1111-1111-111111111111"), invitation, "Titre", null, null,
        new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), false);

    [Theory]
    [InlineData(NotificationType.MemberJoined, true)]
    [InlineData(NotificationType.RsvpAnswered, true)]
    [InlineData(NotificationType.Promoted, false)]
    [InlineData(NotificationType.MaybeRemoved, false)]
    [InlineData(NotificationType.MatchChanged, false)]
    [InlineData(NotificationType.MatchCancelled, false)]
    public void Only_a_join_or_an_answer_is_for_the_organizer(NotificationType type, bool expected)
    {
        // Arrange

        // Act
        var forOrganizer = NotificationRules.ForOrganizer(type);

        // Assert
        forOrganizer.Should().Be(expected);
    }

    [Fact]
    public void The_organizer_is_led_to_the_match_or_the_team()
    {
        // Arrange
        var match = Make(NotificationType.RsvpAnswered, InvitationTarget.Match, null);
        var team = Make(NotificationType.MemberJoined, InvitationTarget.Team, null);

        // Act
        var matchRoute = NotificationRules.Route(match);
        var teamRoute = NotificationRules.Route(team);

        // Assert
        matchRoute.Should().Be("matchs/11111111-1111-1111-1111-111111111111");
        teamRoute.Should().Be("equipes/11111111-1111-1111-1111-111111111111");
    }

    [Fact]
    public void A_guest_is_led_to_the_page_he_joined()
    {
        // Arrange
        var invitation = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var notification = Make(NotificationType.Promoted, InvitationTarget.Match, invitation);

        // Act
        var route = NotificationRules.Route(notification);

        // Assert
        route.Should().Be("adhesions/match/22222222-2222-2222-2222-222222222222");
    }

    [Fact]
    public void A_guest_notification_without_a_link_leads_nowhere()
    {
        // Arrange
        var notification = Make(NotificationType.MatchCancelled, InvitationTarget.Match, null);

        // Act
        var route = NotificationRules.Route(notification);

        // Assert
        route.Should().BeNull();
    }
}
