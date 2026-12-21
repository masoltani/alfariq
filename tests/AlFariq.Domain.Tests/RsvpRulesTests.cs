using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>US-027 : ce que chacun peut répondre à une invitation, et le délai du « peut-être ».</summary>
public class RsvpRulesTests
{
    private static readonly DateTimeOffset Kickoff = new(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

    private static MatchSnapshot Match(MaybeAction action = MaybeAction.Remove, int hours = 24) => new(
        Kickoff, 60, SportCatalog.FootballCode, 5, false, null, MatchStatus.Planned, [], hours, action);

    [Theory]
    [InlineData(null, RsvpAnswer.Yes, RsvpResponse.Yes)]
    [InlineData(null, RsvpAnswer.Maybe, RsvpResponse.Maybe)]
    [InlineData(null, RsvpAnswer.No, RsvpResponse.No)]
    [InlineData(RsvpResponse.Maybe, RsvpAnswer.Yes, RsvpResponse.Yes)]
    [InlineData(RsvpResponse.Maybe, RsvpAnswer.Withdraw, RsvpResponse.Withdrawn)]
    [InlineData(RsvpResponse.Yes, RsvpAnswer.Withdraw, RsvpResponse.Withdrawn)]
    [InlineData(RsvpResponse.Waiting, RsvpAnswer.Withdraw, RsvpResponse.Withdrawn)]
    public void A_permitted_change_gives_the_new_response(RsvpResponse? current, RsvpAnswer answer, RsvpResponse expected)
    {
        // Arrange

        // Act
        var next = RsvpRules.Next(current, answer);

        // Assert
        next.Should().Be(expected);
    }

    [Theory]
    [InlineData(null, RsvpAnswer.Withdraw)]
    [InlineData(RsvpResponse.Yes, RsvpAnswer.Yes)]
    [InlineData(RsvpResponse.Yes, RsvpAnswer.Maybe)]
    [InlineData(RsvpResponse.Yes, RsvpAnswer.No)]
    [InlineData(RsvpResponse.Maybe, RsvpAnswer.Maybe)]
    [InlineData(RsvpResponse.Maybe, RsvpAnswer.No)]
    [InlineData(RsvpResponse.No, RsvpAnswer.Yes)]
    [InlineData(RsvpResponse.No, RsvpAnswer.Maybe)]
    [InlineData(RsvpResponse.No, RsvpAnswer.Withdraw)]
    [InlineData(RsvpResponse.Withdrawn, RsvpAnswer.Yes)]
    [InlineData(RsvpResponse.Removed, RsvpAnswer.Yes)]
    [InlineData(RsvpResponse.Removed, RsvpAnswer.Maybe)]
    public void Any_other_change_is_refused(RsvpResponse? current, RsvpAnswer answer)
    {
        // Arrange

        // Act
        var next = RsvpRules.Next(current, answer);

        // Assert
        next.Should().BeNull();
    }

    [Theory]
    [InlineData(RsvpResponse.No, true)]
    [InlineData(RsvpResponse.Withdrawn, true)]
    [InlineData(RsvpResponse.Removed, true)]
    [InlineData(RsvpResponse.Yes, false)]
    [InlineData(RsvpResponse.Maybe, false)]
    public void Only_a_refusal_or_a_withdrawal_is_final(RsvpResponse response, bool final)
    {
        // Arrange

        // Act
        var result = RsvpRules.IsFinal(response);

        // Assert
        result.Should().Be(final);
    }

    [Fact]
    public void The_sources_of_a_response_match_the_permitted_changes()
    {
        // Arrange
        var all = Enum.GetValues<RsvpAnswer>();

        // Act
        var consistent = Enum.GetValues<RsvpResponse>().All(current =>
            all.All(answer => RsvpRules.Next(current, answer) is not { } next
                || RsvpRules.Sources(next).Contains(current)));

        // Assert
        consistent.Should().BeTrue();
        RsvpRules.Sources(RsvpResponse.No).Should().BeEmpty();
    }

    [Fact]
    public void The_maybe_deadline_is_the_chosen_number_of_hours_before_the_match()
    {
        // Arrange
        var match = Match(MaybeAction.Remind, hours: 12);

        // Act
        var deadline = RsvpRules.MaybeDeadline(match);

        // Assert
        deadline.Should().Be(Kickoff.AddHours(-12));
    }

    [Fact]
    public void No_deadline_is_asked_when_the_organizer_does_nothing()
    {
        // Arrange
        var match = Match(MaybeAction.None);

        // Act
        var deadline = RsvpRules.MaybeDeadline(match);

        // Assert
        deadline.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(169)]
    public void A_match_copy_with_a_deadline_out_of_limits_is_refused(int hours)
    {
        // Arrange
        var match = Match(hours: hours);

        // Act
        var problem = SharedMatchRules.Validate(match);

        // Assert
        problem.Should().NotBeNull();
    }

    [Fact]
    public void Places_left_count_the_confirmed_guests()
    {
        // Arrange
        var rsvp = new MatchRsvp(null, Yes: 3, Maybe: 1, No: 0, null, null);
        var view = new SharedMatchView(Guid.NewGuid(), Match() with { Players = ["A", "B"] }, Kickoff, rsvp);

        // Act
        var left = view.PlacesLeft;

        // Assert
        left.Should().Be(5);
    }

    [Fact]
    public void The_capacity_for_guests_is_what_the_organizer_has_not_filled()
    {
        // Arrange
        var match = Match() with { Players = ["Karim", "Sami"] };

        // Act
        var capacity = RsvpRules.Capacity(match);

        // Assert
        capacity.Should().Be(8);
    }

    [Fact]
    public void Waiting_ranks_follow_the_order_of_arrival_and_ignore_other_answers()
    {
        // Arrange
        var early = Guid.NewGuid();
        var late = Guid.NewGuid();
        var other = Guid.NewGuid();
        var records = new[]
        {
            (late, RsvpResponse.Waiting, Kickoff.AddHours(-2)),
            (other, RsvpResponse.Yes, Kickoff.AddHours(-5)),
            (early, RsvpResponse.Waiting, Kickoff.AddHours(-3)),
        };

        // Act
        var ranks = RsvpRules.WaitingRanks(records);

        // Assert
        ranks.Should().HaveCount(2);
        ranks[early].Should().Be(1);
        ranks[late].Should().Be(2);
    }

    [Fact]
    public void A_waiting_guest_can_not_be_removed_by_the_maybe_rule_and_can_not_answer_again()
    {
        // Arrange

        // Act
        var again = RsvpRules.Next(RsvpResponse.Waiting, RsvpAnswer.Yes);

        // Assert
        again.Should().BeNull();
        RsvpRules.IsFinal(RsvpResponse.Waiting).Should().BeFalse();
    }
}
