using System.Text.Json.Nodes;
using AlFariq.Application;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;
using Microsoft.Extensions.DependencyInjection;

class Program
{
    static async Task Main()
    {
        var clock = new FakeClock();
        var app = MatchTestHost.Create(clock);

        for (int i = 0; i < 10; i++)
        {
            await RunTest(app, clock);
        }

        app.Dispose();
    }

    static async Task RunTest(ServiceProvider app, FakeClock clock)
    {
        var Evening = new MatchInput(new DateOnly(2026, 11, 20), new TimeOnly(20, 0), 5);

        // Create profile
        await app.GetRequiredService<ProfileService>().SaveAsync(new ProfileInput("Sam"));

        // Create match
        var matches = app.GetRequiredService<MatchService>();
        var match = (await matches.CreateAsync(Evening)).Id;

        // Add player and assign
        var player = (await app.GetRequiredService<SquadService>().AddNewPlayerAsync(match, "Karim")).Id;
        await app.GetRequiredService<LineupService>().AssignAsync(match, player, TeamSide.A);
        clock.Advance(TimeSpan.FromSeconds(1));

        // Save result
        await app.GetRequiredService<ResultService>()
            .SaveAsync(match, new ResultInput(1, 0, [new PlayerTally(player, Goals: 1)]));

        // Add event
        await app.GetRequiredService<ResultService>()
            .AddEventAsync(match, new EventInput(MatchEventType.OwnGoal, player, 12));

        // Export backup
        var file = await app.GetRequiredService<BackupService>().ExportAsync();
        var json = JsonNode.Parse(file.Content)!;

        // Verify event and test v1 format
        var events = json["data"]!["events"]!.AsArray();
        json["formatVersion"] = 1;
        var result = BackupCodec.Read(json.ToJsonString());

        // Clear data for next iteration
        await app.GetRequiredService<IBackupStore>().ReplaceDataAsync(DataSnapshot.Empty);
    }
}
