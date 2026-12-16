using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>Des changements et des enregistrements de synchronisation pour les tests.</summary>
internal static class SyncSamples
{
    public static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    public static JsonElement Payload(
        Guid id, DateTimeOffset updatedAt, string name = "Ali", DateTimeOffset? deletedAt = null)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = name,
            ["createdAt"] = updatedAt,
            ["updatedAt"] = updatedAt,
            ["deletedAt"] = deletedAt,
        });
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static SyncChange Change(
        Guid id,
        DateTimeOffset updatedAt,
        string name = "Ali",
        DateTimeOffset? known = null,
        DateTimeOffset? deletedAt = null,
        string store = SyncStores.Players) =>
        new(store, id, updatedAt, deletedAt, Payload(id, updatedAt, name, deletedAt), known);

    public static SyncRecord Record(
        Guid id,
        DateTimeOffset updatedAt,
        string name = "Ali",
        long version = 1,
        DateTimeOffset? deletedAt = null,
        string store = SyncStores.Players) =>
        new(store, id, updatedAt, deletedAt, Payload(id, updatedAt, name, deletedAt), version);

    public static SyncRequest Request(string device, long cursor, params SyncChange[] changes) =>
        new(device, cursor, changes);

    public static string Name(JsonElement payload) => payload.GetProperty("name").GetString()!;
}

/// <summary>Une horloge figée.</summary>
internal sealed class FixedClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => SyncSamples.Now;
}
