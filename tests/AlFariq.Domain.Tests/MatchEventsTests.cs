namespace AlFariq.Domain.Tests;

public class MatchEventsTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Sami = Guid.NewGuid();
    private static readonly Guid Alice = Guid.NewGuid();

    // Un match de 60 minutes : les minutes vont de 1 à 90.
    private static readonly Match Hour = new() { DurationMinutes = 60 };

    private static int _tick;

    private static MatchEvent Event(MatchEventType type, Guid player, int? minute = null) => new()
    {
        MatchId = Hour.Id,
        PlayerId = player,
        Type = type,
        Minute = minute,
        CreatedAt = Start.AddSeconds(_tick++),
    };

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(60, true)]
    [InlineData(90, true)]
    [InlineData(0, false)]
    [InlineData(-3, false)]
    [InlineData(91, false)]
    public void A_minute_is_optional_and_between_one_and_the_duration_plus_extra_time(int? minute, bool valid)
    {
        Assert.Equal(valid, MatchEvents.IsValidMinute(Hour, minute));
        Assert.Equal(90, MatchEvents.MaxMinute(Hour));
    }

    [Fact]
    public void Events_follow_the_game_then_those_without_a_minute_in_entry_order()
    {
        var late = Event(MatchEventType.Goal, Sami, 40);
        var unknownFirst = Event(MatchEventType.YellowCard, Alice);
        var early = Event(MatchEventType.Assist, Alice, 12);
        var unknownSecond = Event(MatchEventType.Goal, Sami);

        var ordered = MatchEvents.Chronological([late, unknownFirst, early, unknownSecond]);

        Assert.Equal(new[] { early, late, unknownFirst, unknownSecond }, ordered);
    }

    [Fact]
    public void A_second_yellow_without_red_suggests_a_red_card()
    {
        var first = Event(MatchEventType.YellowCard, Sami, 10);
        var second = Event(MatchEventType.YellowCard, Sami, 50);
        var other = Event(MatchEventType.YellowCard, Alice, 20);

        var warnings = MatchEvents.Warnings(Hour, [first, second, other]);

        Assert.Equal([new EventWarning(second.Id, EventWarningKind.SecondYellow)], warnings);
    }

    [Fact]
    public void A_red_card_ends_the_suggestion_and_flags_what_follows_it()
    {
        var first = Event(MatchEventType.YellowCard, Sami, 10);
        var second = Event(MatchEventType.YellowCard, Sami, 30);
        var red = Event(MatchEventType.RedCard, Sami, 30);
        var after = Event(MatchEventType.Goal, Sami, 45);
        var teammate = Event(MatchEventType.Goal, Alice, 50);

        var warnings = MatchEvents.Warnings(Hour, [first, second, red, after, teammate]);

        Assert.Equal([new EventWarning(after.Id, EventWarningKind.AfterRedCard)], warnings);
    }

    [Fact]
    public void A_minute_beyond_the_planned_duration_is_flagged_but_accepted()
    {
        var extraTime = Event(MatchEventType.Goal, Sami, 75);
        var inTime = Event(MatchEventType.Goal, Sami, 60);

        var warnings = MatchEvents.Warnings(Hour, [extraTime, inTime]);

        Assert.Equal([new EventWarning(extraTime.Id, EventWarningKind.BeyondDuration)], warnings);
    }

    [Fact]
    public void Events_without_minute_never_raise_a_time_based_warning()
    {
        var red = Event(MatchEventType.RedCard, Sami);
        var goal = Event(MatchEventType.Goal, Sami);

        Assert.Empty(MatchEvents.Warnings(Hour, [red, goal]));
    }

    [Theory]
    [InlineData(MatchEventType.YellowCard, true)]
    [InlineData(MatchEventType.RedCard, true)]
    [InlineData(MatchEventType.Goal, false)]
    [InlineData(MatchEventType.OwnGoal, false)]
    [InlineData(MatchEventType.Assist, false)]
    public void Only_yellow_and_red_are_cards(MatchEventType type, bool card)
    {
        Assert.Equal(card, MatchEvents.IsCard(type));
    }
}
