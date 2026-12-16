using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Une entité modifiée sur l'appareil, telle qu'elle est envoyée à l'API (US-022).</summary>
/// <param name="Store">Le magasin local (voir <see cref="SyncStores"/>).</param>
/// <param name="Id">L'identifiant de l'entité, créé par le client.</param>
/// <param name="UpdatedAt">Sa date de dernière modification : la plus récente gagne en cas de conflit.</param>
/// <param name="DeletedAt">Sa date de suppression logique ; null si elle est active.</param>
/// <param name="Payload">L'entité entière, en JSON, comme elle est gardée sur l'appareil.</param>
/// <param name="KnownUpdatedAt">
/// La date de modification de la version du serveur que l'appareil connaît ; null si l'appareil n'a jamais reçu
/// ni envoyé cette entité. Si le serveur a une autre version, deux appareils l'ont modifiée chacun de leur côté :
/// c'est un conflit.
/// </param>
public sealed record SyncChange(
    string Store,
    Guid Id,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt,
    JsonElement Payload,
    DateTimeOffset? KnownUpdatedAt);

/// <summary>Une entité telle que le serveur la garde.</summary>
/// <param name="Version">Numéro d'ordre de l'enregistrement dans le compte : on ne reçoit que le nouveau.</param>
public sealed record SyncRecord(
    string Store,
    Guid Id,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt,
    JsonElement Payload,
    long Version);

/// <summary>Ce que le serveur a fait d'un changement envoyé.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SyncOutcome>))]
public enum SyncOutcome
{
    /// <summary>Le changement est enregistré tel quel.</summary>
    Applied,

    /// <summary>Le serveur avait déjà exactement cette version (envoi rejoué) : rien n'a changé.</summary>
    Duplicate,

    /// <summary>Le serveur a gardé une autre version, plus récente ou corrigée : l'appareil doit l'adopter.</summary>
    Superseded,
}

/// <summary>
/// Le sort d'un changement envoyé. <paramref name="Current"/> n'est donné que s'il est
/// <see cref="SyncOutcome.Superseded"/>.
/// </summary>
public sealed record SyncResult(string Store, Guid Id, SyncOutcome Outcome, SyncRecord? Current);

/// <summary>Une requête de synchronisation : ce que l'appareil envoie et jusqu'où il a déjà tout reçu.</summary>
/// <param name="DeviceId">Identifiant de l'appareil, pour le journal des conflits.</param>
/// <param name="Cursor">Le <see cref="SyncRecord.Version"/> du dernier enregistrement reçu ; 0 au début.</param>
/// <param name="Changes">Les modifications de l'appareil, de la plus ancienne à la plus récente.</param>
public sealed record SyncRequest(string DeviceId, long Cursor, IReadOnlyList<SyncChange> Changes);

/// <summary>La réponse : le sort de chaque changement envoyé, puis ce que les autres appareils ont modifié.</summary>
/// <param name="Results">Un résultat par changement envoyé, dans le même ordre.</param>
/// <param name="Changes">Les enregistrements plus récents que le curseur de la requête (une page).</param>
/// <param name="Cursor">Le curseur à renvoyer la fois suivante.</param>
/// <param name="HasMore">Vrai s'il reste des enregistrements à recevoir : redemander tout de suite.</param>
/// <param name="Reset">
/// Vrai si le curseur de l'appareil dépassait celui du serveur (base restaurée ou vidée) : l'appareil doit tout
/// renvoyer, et la page reçue repart du début.
/// </param>
public sealed record SyncResponse(
    IReadOnlyList<SyncResult> Results,
    IReadOnlyList<SyncRecord> Changes,
    long Cursor,
    bool HasMore,
    bool Reset);
