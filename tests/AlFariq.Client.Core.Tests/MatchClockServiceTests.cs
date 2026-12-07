using System.Text.Json.Nodes;
using AlFariq.Application;
using AlFariq.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

public sealed class MatchClockServiceTests : IDisposable
{
    private static readonly MatchInput Evening = new(new DateOnly(2026, 12, 2), new TimeOnly(20, 0), 5);

    private readonly FakeClock _clock = new();
    private readonly ServiceProvider _app;

    public MatchClockServiceTests()
    {
        _app = MatchTestHost.Create(_clock);
    }

    public void Dispose() => _app.Dispose();

    private MatchClockService Clocks => _app.GetRequiredService<MatchClockService>();

    private MatchService Matches => _app.GetRequiredService<MatchService>();

    private ResultService Results => _app.GetRequiredService<ResultService>();

    private async Task<Guid> NewMatchAsync(MatchInput? input = null) =>
        (await Matches.CreateAsync(input ?? Evening)).Id;

    private async Task<MatchClock> ClockOfAsync(Guid match) => (await Results.GetAsync(match))!.Match.Clock;

    [Fact]
    public async Task A_new_match_has_a_clock_that_nobody_started()
    {
        var match = await NewMatchAsync();

        Assert.Equal(ClockState.NotStarted, (await ClockOfAsync(match)).State);
        // Saisir un événement ou un résultat ne le lance pas non plus.
        await Results.SaveAsync(match, new ResultInput(1, 0), CancellationToken.None);
        Assert.Equal(ClockState.NotStarted, (await ClockOfAsync(match)).State);
    }

    [Fact]
    public async Task The_clock_is_started_paused_resumed_and_stopped_by_the_organizer()
    {
        var match = await NewMatchAsync();

        await Clocks.StartAsync(match);
        _clock.Advance(TimeSpan.FromMinutes(45));
        await Clocks.PauseAsync(match);
        _clock.Advance(TimeSpan.FromMinutes(15));
        await Clocks.ResumeAsync(match);
        _clock.Advance(TimeSpan.FromMinutes(10));
        var running = await ClockOfAsync(match);
        await Clocks.StopAsync(match);
        var stopped = await ClockOfAsync(match);

        Assert.Equal(ClockState.Running, running.State);
        Assert.Equal(TimeSpan.FromMinutes(55), running.Elapsed(_clock.GetUtcNow()));
        Assert.Equal(ClockState.Stopped, stopped.State);
        Assert.Equal(TimeSpan.FromMinutes(55), stopped.Elapsed(_clock.GetUtcNow().AddDays(1)));
    }

    [Fact]
    public async Task The_clock_never_changes_the_status_of_the_match()
    {
        var match = await NewMatchAsync();

        await Clocks.StartAsync(match);
        await Clocks.StopAsync(match);

        Assert.Equal(MatchStatus.Planned, (await Results.GetAsync(match))!.Match.Status);
    }

    [Fact]
    public async Task A_command_that_does_not_fit_the_state_changes_nothing()
    {
        var match = await NewMatchAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Clocks.PauseAsync(match));
        await Clocks.StartAsync(match);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Clocks.StartAsync(match));

        Assert.Equal(ClockState.Running, (await ClockOfAsync(match)).State);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Clocks.StartAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task A_cancelled_match_or_a_sport_without_events_has_no_clock()
    {
        var cancelled = await NewMatchAsync();
        await Matches.CancelAsync(cancelled);
        var basket = await NewMatchAsync(Evening with { SportCode = "basketball" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => Clocks.StartAsync(cancelled));
        await Assert.ThrowsAsync<ArgumentException>(() => Clocks.StartAsync(basket));
    }

    [Fact]
    public async Task Resetting_the_clock_leaves_the_recorded_minutes_alone()
    {
        var match = await NewMatchAsync();
        var player = (await _app.GetRequiredService<SquadService>().AddNewPlayerAsync(match, "Sami")).Id;
        await _app.GetRequiredService<LineupService>().AssignAsync(match, player, TeamSide.A);
        await Clocks.StartAsync(match);
        await Results.AddEventAsync(match, new EventInput(MatchEventType.Goal, player, 12));
        await Clocks.StopAsync(match);

        await Clocks.ResetAsync(match);
        var sheet = (await Results.GetAsync(match))!;

        Assert.Equal(ClockState.NotStarted, sheet.Match.Clock.State);
        Assert.Equal(12, Assert.Single(sheet.EventList).Minute);
    }

    [Fact]
    public async Task Clearing_the_result_resets_the_clock_and_editing_the_match_keeps_it()
    {
        var match = await NewMatchAsync();
        await Clocks.StartAsync(match);
        await Matches.UpdateAsync(match, Evening with { Location = "Stade" });
        Assert.Equal(ClockState.Running, (await ClockOfAsync(match)).State);

        await Results.SaveAsync(match, new ResultInput(1, 0));
        Assert.Equal(ClockState.Running, (await ClockOfAsync(match)).State);
        await Results.ClearAsync(match);

        Assert.Equal(ClockState.NotStarted, (await ClockOfAsync(match)).State);
    }

    [Fact]
    public async Task The_clock_is_part_of_the_backup_and_an_inconsistent_one_is_refused()
    {
        var match = await NewMatchAsync();
        await Clocks.StartAsync(match);
        _clock.Advance(TimeSpan.FromMinutes(20));
        await Clocks.PauseAsync(match);
        var file = await _app.GetRequiredService<BackupService>().ExportAsync();

        var read = Assert.IsType<BackupContent>(BackupCodec.Read(file.Content).Content);
        Assert.Equal(ClockState.Paused, read.Data.Matches.Single().Clock.State);
        Assert.Equal(TimeSpan.FromMinutes(20), read.Data.Matches.Single().Clock.Elapsed(_clock.GetUtcNow()));

        var json = JsonNode.Parse(file.Content)!;
        json["data"]!["matches"]![0]!["clock"]!["runs"]![0]!["end"] = null;
        json["data"]!["matches"]![0]!["clock"]!["runs"]!.AsArray().Add(
            new JsonObject { ["start"] = _clock.GetUtcNow().ToString("O") });
        var damaged = BackupCodec.Read(json.ToJsonString());

        Assert.Null(damaged.Content);
        Assert.Equal(BackupSection.Matches, damaged.Section);
    }
}
