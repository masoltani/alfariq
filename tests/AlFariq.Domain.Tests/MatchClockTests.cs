using System.Text.Json;

namespace AlFariq.Domain.Tests;

public class MatchClockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 25, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_clock_is_not_started_and_never_runs_by_itself()
    {
        var match = new Match();

        Assert.Equal(ClockState.NotStarted, match.Clock.State);
        Assert.Equal(TimeSpan.Zero, match.Clock.Elapsed(T0.AddHours(5)));
        Assert.Null(MatchEvents.SuggestedMinute(match, T0.AddHours(5)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(59, 1)]
    [InlineData(60, 2)]
    [InlineData(61 * 60, 62)]
    public void The_first_minute_lasts_from_0_00_to_0_59(int seconds, int minute)
    {
        var clock = MatchClock.Empty.Start(T0);

        Assert.Equal(minute, clock.Minute(T0.AddSeconds(seconds)));
    }

    [Fact]
    public void Paused_time_does_not_count_and_a_resume_continues_where_it_stopped()
    {
        var clock = MatchClock.Empty
            .Start(T0)
            .Pause(T0.AddMinutes(45))
            .Resume(T0.AddMinutes(60));

        Assert.Equal(ClockState.Running, clock.State);
        Assert.Equal(TimeSpan.FromMinutes(45), clock.Elapsed(T0.AddMinutes(60)));
        Assert.Equal(TimeSpan.FromMinutes(55), clock.Elapsed(T0.AddMinutes(70)));
        Assert.Equal(56, clock.Minute(T0.AddMinutes(70)));
        Assert.Equal(ClockState.Paused, clock.Pause(T0.AddMinutes(70)).State);
        Assert.Equal(TimeSpan.FromMinutes(55), clock.Pause(T0.AddMinutes(70)).Elapsed(T0.AddHours(9)));
    }

    [Fact]
    public void A_stopped_clock_keeps_its_time_and_can_only_be_reset()
    {
        var running = MatchClock.Empty.Start(T0);
        var stoppedWhileRunning = running.Stop(T0.AddMinutes(90));
        var stoppedWhilePaused = running.Pause(T0.AddMinutes(30)).Stop(T0.AddMinutes(40));

        Assert.Equal(ClockState.Stopped, stoppedWhileRunning.State);
        Assert.Equal(TimeSpan.FromMinutes(90), stoppedWhileRunning.Elapsed(T0.AddDays(1)));
        Assert.Equal(TimeSpan.FromMinutes(30), stoppedWhilePaused.Elapsed(T0.AddDays(1)));
        Assert.Throws<InvalidOperationException>(() => stoppedWhileRunning.Resume(T0.AddMinutes(91)));
        Assert.Throws<InvalidOperationException>(() => stoppedWhileRunning.Start(T0.AddMinutes(91)));
        Assert.Throws<InvalidOperationException>(() => stoppedWhileRunning.Stop(T0.AddMinutes(91)));
    }

    [Fact]
    public void Commands_that_do_not_fit_the_state_are_refused()
    {
        var running = MatchClock.Empty.Start(T0);
        var paused = running.Pause(T0.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() => MatchClock.Empty.Pause(T0));
        Assert.Throws<InvalidOperationException>(() => MatchClock.Empty.Resume(T0));
        Assert.Throws<InvalidOperationException>(() => MatchClock.Empty.Stop(T0));
        Assert.Throws<InvalidOperationException>(() => running.Start(T0));
        Assert.Throws<InvalidOperationException>(() => running.Resume(T0));
        Assert.Throws<InvalidOperationException>(() => paused.Pause(T0));
    }

    [Fact]
    public void A_device_clock_set_back_never_gives_a_negative_time()
    {
        var clock = MatchClock.Empty.Start(T0);

        Assert.Equal(TimeSpan.Zero, clock.Elapsed(T0.AddHours(-3)));
        Assert.Equal(1, clock.Minute(T0.AddHours(-3)));
    }

    [Fact]
    public void The_suggested_minute_follows_a_running_clock_within_the_accepted_range()
    {
        var match = new Match { DurationMinutes = 60, Clock = MatchClock.Empty.Start(T0) };

        Assert.Equal(13, MatchEvents.SuggestedMinute(match, T0.AddMinutes(12).AddSeconds(5)));
        Assert.Equal(90, MatchEvents.SuggestedMinute(match, T0.AddHours(5)));

        match.Clock = match.Clock.Pause(T0.AddMinutes(30));
        Assert.Null(MatchEvents.SuggestedMinute(match, T0.AddMinutes(31)));
        match.Clock = match.Clock.Stop(T0.AddMinutes(32));
        Assert.Null(MatchEvents.SuggestedMinute(match, T0.AddMinutes(33)));
    }

    [Fact]
    public void The_number_of_resumes_is_limited()
    {
        var clock = MatchClock.Empty.Start(T0);
        for (var index = 1; index < MatchClock.MaxRuns; index++)
        {
            clock = clock.Pause(T0.AddMinutes(index * 2)).Resume(T0.AddMinutes((index * 2) + 1));
        }

        Assert.Equal(MatchClock.MaxRuns, clock.Runs.Count);
        Assert.Throws<InvalidOperationException>(() => clock.Pause(T0.AddDays(1)).Resume(T0.AddDays(2)));
    }

    [Fact]
    public void A_clock_survives_being_saved_and_read_back_as_json()
    {
        var match = new Match { Clock = MatchClock.Empty.Start(T0).Pause(T0.AddMinutes(20)).Resume(T0.AddMinutes(30)) };
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var read = JsonSerializer.Deserialize<Match>(JsonSerializer.Serialize(match, options), options)!;

        Assert.Equal(ClockState.Running, read.Clock.State);
        Assert.Equal(match.Clock.Runs, read.Clock.Runs);
        Assert.Equal(TimeSpan.FromMinutes(25), read.Clock.Elapsed(T0.AddMinutes(35)));
        // Un match enregistré avant le chrono n'a pas de champ : le chrono est simplement à zéro.
        var old = JsonSerializer.Deserialize<Match>("{\"sportCode\":\"football\"}", options)!;
        Assert.Equal(ClockState.NotStarted, old.Clock.State);
    }

    [Fact]
    public void Only_clocks_built_by_the_commands_are_consistent()
    {
        var reordered = new MatchClock([new ClockRun(T0.AddMinutes(5), T0.AddMinutes(6)), new ClockRun(T0)]);
        var openInTheMiddle = new MatchClock([new ClockRun(T0), new ClockRun(T0.AddMinutes(1), T0.AddMinutes(2))]);
        var backwards = new MatchClock([new ClockRun(T0.AddMinutes(5), T0)]);
        var stoppedOpen = new MatchClock([new ClockRun(T0)], Stopped: true);
        var stoppedEmpty = new MatchClock([], Stopped: true);

        Assert.True(MatchClock.Empty.IsConsistent());
        Assert.True(MatchClock.Empty.Start(T0).Pause(T0.AddMinutes(1)).Resume(T0.AddMinutes(2)).IsConsistent());
        Assert.True(MatchClock.Empty.Start(T0).Stop(T0.AddMinutes(1)).IsConsistent());
        Assert.All(
            new[] { reordered, openInTheMiddle, backwards, stoppedOpen, stoppedEmpty },
            clock => Assert.False(clock.IsConsistent()));
    }
}
