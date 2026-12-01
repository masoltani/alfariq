using System.Reflection;
using System.Text.Json.Nodes;
using AlFariq.Application;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>Sauvegarde et restauration (US-015) à partir de ce qui est réellement enregistré.</summary>
public sealed class BackupServiceTests : IDisposable
{
    private static readonly MatchInput Evening = new(new DateOnly(2026, 11, 20), new TimeOnly(20, 0), 5);

    private readonly FakeClock _clock = new();
    private readonly ServiceProvider _app;
    private readonly ServiceProvider _otherDevice;

    public BackupServiceTests()
    {
        _app = MatchTestHost.Create(_clock);
        _otherDevice = MatchTestHost.Create(_clock);
    }

    public void Dispose()
    {
        _app.Dispose();
        _otherDevice.Dispose();
    }

    private static BackupService BackupOf(ServiceProvider app) => app.GetRequiredService<BackupService>();

    private static Task<DataSnapshot> DataOf(ServiceProvider app) =>
        app.GetRequiredService<IBackupStore>().ReadDataAsync();

    /// <summary>Un profil, un match terminé avec un buteur et un match supprimé.</summary>
    private async Task<(Guid match, Guid player)> FillAsync(ServiceProvider app)
    {
        await app.GetRequiredService<ProfileService>().SaveAsync(new ProfileInput("Sam"));
        var matches = app.GetRequiredService<MatchService>();
        var match = (await matches.CreateAsync(Evening)).Id;
        var player = (await app.GetRequiredService<SquadService>().AddNewPlayerAsync(match, "Karim")).Id;
        await app.GetRequiredService<LineupService>().AssignAsync(match, player, TeamSide.A);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await app.GetRequiredService<ResultService>()
            .SaveAsync(match, new ResultInput(1, 0, [new PlayerTally(player, Goals: 1)]));
        var removed = (await matches.CreateAsync(Evening)).Id;
        await matches.DeleteAsync(removed);
        _clock.Advance(TimeSpan.FromSeconds(1));
        return (match, player);
    }

    private static BackupContent Read(BackupFile file) =>
        Assert.IsType<BackupContent>(BackupCodec.Read(file.Content).Content);

    [Fact]
    public async Task The_file_is_versioned_and_holds_every_entity_even_deleted_ones()
    {
        _ = await FillAsync(_app);

        var file = await BackupOf(_app).ExportAsync();

        var json = JsonNode.Parse(file.Content)!;
        Assert.Equal("AlFariq", (string?)json["application"]);
        Assert.Equal(BackupCodec.FormatVersion, (int)json["formatVersion"]!);
        Assert.Equal(AppInfo.Version, (string?)json["appVersion"]);
        foreach (var list in new[] { "profiles", "players", "matches", "participants", "sides", "events" })
        {
            Assert.NotEmpty(json["data"]![list]!.AsArray());
        }

        Assert.Equal(2, json["data"]!["matches"]!.AsArray().Count);
        Assert.Equal(1, file.Matches);
        Assert.Equal("alfariq-sauvegarde-2026-11-25.json", file.FileName);
        Assert.Equal("alfariq-sauvegarde-2026-11-25.txt", file.ShareFileName);
    }

    [Fact]
    public async Task Every_data_comes_back_on_a_new_device()
    {
        var (match, _) = await FillAsync(_app);
        var file = await BackupOf(_app).ExportAsync();

        await BackupOf(_otherDevice).ImportAsync(Read(file), ImportMode.Replace);

        var original = await DataOf(_app);
        var restored = await DataOf(_otherDevice);
        Assert.True(DataMerge.SameData(original, restored));
        // Les dates aussi sont conservées.
        Assert.Equal(
            original.All().Select(entity => (entity.Id, entity.CreatedAt, entity.UpdatedAt, entity.DeletedAt)).Order(),
            restored.All().Select(entity => (entity.Id, entity.CreatedAt, entity.UpdatedAt, entity.DeletedAt)).Order());
        var sheet = await _otherDevice.GetRequiredService<ResultService>().GetAsync(match);
        Assert.Equal(new MatchScore(1, 0), sheet!.Score);
        Assert.Equal(file.ExportedAt, (await BackupOf(_otherDevice).GetJournalAsync()).LastBackupAt);
    }

    [Fact]
    public void Every_kind_of_entity_belongs_to_the_backup()
    {
        var kinds = typeof(Entity).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Entity)) && !type.IsAbstract);
        var saved = typeof(DataSnapshot).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.PropertyType.GetGenericArguments()[0]);

        Assert.Equal(kinds.Select(type => type.Name).Order(), saved.Select(type => type.Name).Order());
    }

    [Fact]
    public async Task Every_data_store_is_replaced_by_an_import()
    {
        var documents = _app.GetRequiredService<IDocumentStore>();
        var stores = LocalSchema.Migrations
            .SelectMany(migration => migration.CreateStores)
            .Select(store => store.Name)
            .Where(name => name != LocalSchema.MetaStore)
            .ToList();
        foreach (var store in stores)
        {
            await documents.PutAsync(store, "ancien", "{}");
        }

        await _app.GetRequiredService<IBackupStore>().ReplaceDataAsync(DataSnapshot.Empty);

        foreach (var store in stores)
        {
            Assert.Empty(await documents.GetAllAsync(store));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("bonjour")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{ "application": "Autre", "formatVersion": 1 }""")]
    [InlineData("""{ "application": "AlFariq", "formatVersion": 1""")]
    public void A_foreign_or_truncated_file_is_refused(string text)
    {
        var result = BackupCodec.Read(text);

        Assert.Null(result.Content);
        Assert.Equal(BackupError.NotABackup, result.Error);
    }

    [Fact]
    public async Task A_file_from_a_newer_version_is_refused()
    {
        var json = await ExportedJsonAsync();
        json["formatVersion"] = BackupCodec.FormatVersion + 1;
        // Même si son contenu a changé de forme.
        json["data"] = "autre chose";

        var result = BackupCodec.Read(json.ToJsonString());

        Assert.Null(result.Content);
        Assert.Equal(BackupError.NewerVersion, result.Error);
    }

    [Theory]
    [InlineData("matches", "id", null)]
    [InlineData("matches", "status", "\"Inconnu\"")]
    [InlineData("matches", "status", "7")]
    [InlineData("matches", "playersPerSide", "0")]
    [InlineData("matches", "startsAt", "\"demain\"")]
    [InlineData("players", "name", "null")]
    [InlineData("players", "level", "9")]
    [InlineData("participants", "playerId", null)]
    [InlineData("sides", "score", "-1")]
    [InlineData("events", "matchId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("profiles", "updatedAt", null)]
    public async Task A_damaged_item_is_refused_and_located(string list, string property, string? value)
    {
        var json = await ExportedJsonAsync();
        var item = json["data"]![list]![0]!.AsObject();
        // null : la propriété disparaît ; sinon elle prend la valeur donnée.
        item.Remove(property);
        if (value is not null)
        {
            item[property] = JsonNode.Parse(value);
        }

        var result = BackupCodec.Read(json.ToJsonString());

        Assert.Null(result.Content);
        Assert.Equal(BackupError.Corrupted, result.Error);
        Assert.Equal(Enum.Parse<BackupSection>(list, ignoreCase: true), result.Section);
        Assert.Equal(1, result.ItemNumber);
    }

    [Fact]
    public async Task A_version_1_file_is_still_importable_and_new_events_roundtrip()
    {
        var (match, sami) = await FillAsync(_app);
        await _app.GetRequiredService<ResultService>()
            .AddEventAsync(match, new EventInput(MatchEventType.OwnGoal, sami, 12));
        var file = await BackupOf(_app).ExportAsync();
        var json = JsonNode.Parse(file.Content)!;
        var events = json["data"]!["events"]!.AsArray();

        Assert.Contains(events, item => (string?)item!["type"] == "OwnGoal" && (int?)item["minute"] == 12);

        json["formatVersion"] = 1;
        Assert.NotNull(BackupCodec.Read(json.ToJsonString()).Content);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("5000")]
    public async Task An_event_minute_out_of_range_is_refused(string minute)
    {
        var json = await ExportedJsonAsync();
        json["data"]!["events"]![0]!.AsObject()["minute"] = JsonNode.Parse(minute);

        var result = BackupCodec.Read(json.ToJsonString());

        Assert.Null(result.Content);
        Assert.Equal(BackupSection.Events, result.Section);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"00000000-0000-0000-0000-000000000000\"")]
    public async Task A_substitution_without_a_player_coming_on_is_refused(string? replacement)
    {
        var json = await ExportedJsonAsync();
        var item = json["data"]!["events"]![0]!.AsObject();
        item["type"] = "Substitution";
        item.Remove("replacementPlayerId");
        if (replacement is not null)
        {
            item["replacementPlayerId"] = JsonNode.Parse(replacement);
        }

        var result = BackupCodec.Read(json.ToJsonString());

        Assert.Null(result.Content);
        Assert.Equal(BackupSection.Events, result.Section);
    }

    [Fact]
    public async Task A_missing_list_or_a_repeated_identifier_is_refused()
    {
        var incomplete = await ExportedJsonAsync();
        incomplete["data"]!.AsObject().Remove("events");
        var repeated = await ExportedJsonAsync();
        var players = repeated["data"]!["players"]!.AsArray();
        players.Add(players[0]!.DeepClone());

        Assert.Equal(BackupSection.Events, BackupCodec.Read(incomplete.ToJsonString()).Section);
        var result = BackupCodec.Read(repeated.ToJsonString());
        Assert.Equal(BackupSection.Players, result.Section);
        Assert.Equal(players.Count, result.ItemNumber);
    }

    [Fact]
    public async Task A_file_saved_with_a_byte_order_mark_is_accepted()
    {
        _ = await FillAsync(_app);
        var file = await BackupOf(_app).ExportAsync();

        Assert.NotNull(BackupCodec.Read("﻿" + file.Content).Content);
    }

    [Fact]
    public async Task A_preview_changes_nothing()
    {
        _ = await FillAsync(_app);
        var content = Read(await BackupOf(_app).ExportAsync());
        _ = await FillAsync(_otherDevice);
        var before = await DataOf(_otherDevice);

        var preview = await BackupOf(_otherDevice).PreviewAsync(content);

        Assert.NotNull(preview.Owner);
        Assert.Equal(1, preview.Merge.NewMatches);
        Assert.Equal(1, preview.Replace.Matches);
        Assert.True(DataMerge.SameData(before, await DataOf(_otherDevice)));
    }

    [Theory]
    [InlineData(ImportMode.Merge)]
    [InlineData(ImportMode.Replace)]
    public async Task A_failed_import_leaves_the_data_unchanged(ImportMode mode)
    {
        _ = await FillAsync(_app);
        var content = Read(await BackupOf(_app).ExportAsync());
        _ = await FillAsync(_otherDevice);
        var before = await DataOf(_otherDevice);
        ((InMemoryDocumentStore)_otherDevice.GetRequiredService<IDocumentStore>()).FailNextReplace = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => BackupOf(_otherDevice).ImportAsync(content, mode));

        Assert.True(DataMerge.SameData(before, await DataOf(_otherDevice)));
        Assert.Null((await BackupOf(_otherDevice).GetJournalAsync()).LastBackupAt);
    }

    [Fact]
    public async Task A_merge_gathers_two_devices_and_can_be_repeated()
    {
        _ = await FillAsync(_app);
        var content = Read(await BackupOf(_app).ExportAsync());
        _ = await FillAsync(_otherDevice);

        await BackupOf(_otherDevice).ImportAsync(content, ImportMode.Merge);
        var once = await DataOf(_otherDevice);
        var again = await BackupOf(_otherDevice).PreviewAsync(content);
        await BackupOf(_otherDevice).ImportAsync(content, ImportMode.Merge);

        var statistics = await _otherDevice.GetRequiredService<StatisticsService>().GetAsync();
        Assert.Equal(2, statistics.Matches.Count);
        Assert.Single((await DataOf(_otherDevice)).Profiles);
        Assert.Equal(0, again.Merge.NewMatches);
        Assert.Empty(again.Merge.Conflicts);
        Assert.True(DataMerge.SameData(once, await DataOf(_otherDevice)));
        // L'appareil a plus que le fichier : il n'est pas considéré comme sauvegardé.
        Assert.Null((await BackupOf(_otherDevice).GetJournalAsync()).LastBackupAt);
    }

    [Fact]
    public async Task An_older_file_merged_back_does_not_undo_later_changes()
    {
        var (match, _) = await FillAsync(_app);
        var content = Read(await BackupOf(_app).ExportAsync());
        await _app.GetRequiredService<MatchService>().CancelAsync(await NewMatchAsync(_app));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await _app.GetRequiredService<MatchService>().DeleteAsync(match);
        var before = await DataOf(_app);

        await BackupOf(_app).ImportAsync(content, ImportMode.Merge);

        Assert.True(DataMerge.SameData(before, await DataOf(_app)));
    }

    [Fact]
    public async Task The_reminder_follows_the_backups()
    {
        for (var i = 0; i < BackupReminderPolicy.MatchThreshold; i++)
        {
            await NewMatchAsync(_app);
        }

        var backups = BackupOf(_app);
        Assert.NotNull(await backups.GetReminderAsync());

        await backups.SnoozeReminderAsync();
        Assert.Null(await backups.GetReminderAsync());
        _clock.Advance(BackupReminderPolicy.Snooze);
        Assert.NotNull(await backups.GetReminderAsync());

        // Préparer le fichier ne suffit pas : il faut l'avoir enregistré.
        var file = await backups.ExportAsync();
        Assert.NotNull(await backups.GetReminderAsync());
        await backups.MarkSavedAsync(file.ExportedAt);
        Assert.Null(await backups.GetReminderAsync());
    }

    [Fact]
    public async Task A_backup_date_is_never_in_the_future_nor_moved_back()
    {
        var backups = BackupOf(_app);
        var now = _clock.GetUtcNow();

        await backups.MarkSavedAsync(now.AddDays(3));
        Assert.Equal(now, (await backups.GetJournalAsync()).LastBackupAt);

        await backups.MarkSavedAsync(now.AddDays(-3));
        Assert.Equal(now, (await backups.GetJournalAsync()).LastBackupAt);
    }

    private static async Task<Guid> NewMatchAsync(ServiceProvider app) =>
        (await app.GetRequiredService<MatchService>().CreateAsync(Evening)).Id;

    private async Task<JsonNode> ExportedJsonAsync()
    {
        _ = await FillAsync(_app);
        var file = await BackupOf(_app).ExportAsync();
        return JsonNode.Parse(file.Content)!;
    }
}
