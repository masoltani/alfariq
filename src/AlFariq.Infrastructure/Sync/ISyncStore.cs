using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Infrastructure;

/// <summary>Une entrée du journal des conflits : deux appareils ont modifié la même entité.</summary>
/// <param name="Kept">
/// <see cref="KeptStored"/> si le serveur a gardé sa version, <see cref="KeptIncoming"/> si c'est celle de l'appareil.
/// </param>
public sealed record SyncConflict(
    Guid UserId,
    string Store,
    Guid RecordId,
    string DeviceId,
    DateTimeOffset DetectedAt,
    string Kept,
    DateTimeOffset KeptUpdatedAt,
    DateTimeOffset DiscardedUpdatedAt,
    JsonElement DiscardedPayload)
{
    public const string KeptStored = "stored";

    public const string KeptIncoming = "incoming";
}

/// <summary>Une page d'enregistrements plus récents qu'un curseur.</summary>
/// <param name="Records">Les enregistrements, du plus ancien au plus récent.</param>
/// <param name="HasMore">Vrai s'il en reste après cette page.</param>
/// <param name="LastVersion">Le dernier numéro attribué dans le compte (0 si rien n'a jamais été envoyé).</param>
public sealed record SyncPage(IReadOnlyList<SyncRecord> Records, bool HasMore, long LastVersion);

/// <summary>Les entités synchronisées d'un compte (US-022), gardées en JSON, une ligne par entité.</summary>
public interface ISyncStore
{
    /// <summary>
    /// Ouvre une écriture : un seul envoi à la fois par compte, pour que les numéros de version soient attribués et
    /// validés dans l'ordre (un appareil ne manque alors jamais un enregistrement). Tout réussit ou rien ne change.
    /// </summary>
    Task<ISyncWork> BeginWriteAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Les enregistrements après <paramref name="cursor"/>, au plus <paramref name="limit"/>.</summary>
    Task<SyncPage> ReadSinceAsync(Guid userId, long cursor, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Une écriture en cours (voir <see cref="ISyncStore.BeginWriteAsync"/>). Sans <see cref="CommitAsync"/>, annulée.
/// </summary>
public interface ISyncWork : IAsyncDisposable
{
    /// <summary>Le dernier numéro de version attribué avant cette écriture.</summary>
    long LastVersion { get; }

    Task<SyncRecord?> FindAsync(string store, Guid id, CancellationToken cancellationToken);

    /// <summary>Crée ou remplace l'enregistrement, qui porte son numéro de version.</summary>
    Task SaveAsync(SyncRecord record, string deviceId, CancellationToken cancellationToken);

    Task AddConflictAsync(SyncConflict conflict, CancellationToken cancellationToken);

    /// <summary>Valide l'écriture ; <paramref name="lastVersion"/> est le dernier numéro attribué.</summary>
    Task CommitAsync(long lastVersion, CancellationToken cancellationToken);
}
