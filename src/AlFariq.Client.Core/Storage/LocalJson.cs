using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Storage;

/// <summary>La forme des documents enregistrés : leur clé et leur JSON.</summary>
internal static class LocalJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Key(Guid id) => id.ToString("D");

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new InvalidOperationException("Document local illisible.");
}
