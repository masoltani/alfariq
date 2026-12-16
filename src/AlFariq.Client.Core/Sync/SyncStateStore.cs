using System.Text.Json;
using AlFariq.Client.Core.Storage;

namespace AlFariq.Client.Core.Sync;

/// <summary>Lit et écrit le <see cref="SyncSnapshot"/> dans le magasin technique.</summary>
public sealed class SyncStateStore
{
    private const string Key = "sync";

    private readonly IDocumentStore _store;

    public SyncStateStore(IDocumentStore store) => _store = store;

    public async Task<SyncSnapshot> LoadAsync()
    {
        var json = await _store.GetAsync(LocalSchema.MetaStore, Key);
        if (json is null)
        {
            return new SyncSnapshot();
        }

        try
        {
            return LocalJson.Deserialize<SyncSnapshot>(json);
        }
        catch (JsonException)
        {
            // Illisible : tout redevient « à envoyer » et la réception repart du début. Rien n'est perdu.
            return new SyncSnapshot();
        }
    }

    public Task SaveAsync(SyncSnapshot snapshot) =>
        _store.PutAsync(LocalSchema.MetaStore, Key, LocalJson.Serialize(snapshot));
}
