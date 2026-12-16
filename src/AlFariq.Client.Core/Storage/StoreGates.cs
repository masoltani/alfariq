using System.Collections.Concurrent;

namespace AlFariq.Client.Core.Storage;

/// <summary>
/// Un verrou par magasin local. Le dépôt et la synchronisation lisent puis réécrivent des documents : sans verrou
/// commun, une modification de l'utilisateur et l'arrivée d'une version d'un autre appareil pourraient s'écraser.
/// </summary>
internal static class StoreGates
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);

    public static SemaphoreSlim For(string store) => Gates.GetOrAdd(store, _ => new SemaphoreSlim(1, 1));
}
