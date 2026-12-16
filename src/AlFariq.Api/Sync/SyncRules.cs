using System.Text.Json;
using System.Text.Json.Nodes;
using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>Ce que le serveur fait d'un changement (<see cref="SyncRules.Decide"/>).</summary>
/// <param name="Outcome">Le sort annoncé à l'appareil.</param>
/// <param name="Store">La version à enregistrer (sans numéro de version) ; null s'il n'y a rien à écrire.</param>
/// <param name="Discarded">La version écartée, pour le journal des conflits ; null s'il n'y a pas de conflit.</param>
public sealed record SyncDecision(SyncOutcome Outcome, SyncRecord? Store, SyncDiscard? Discarded);

/// <summary>La version perdante d'un conflit.</summary>
/// <param name="UpdatedAt">Sa date de modification.</param>
/// <param name="Payload">Son contenu.</param>
/// <param name="IncomingKept">Vrai si l'on a gardé la version de l'appareil, faux si c'est celle du serveur.</param>
public sealed record SyncDiscard(DateTimeOffset UpdatedAt, JsonElement Payload, bool IncomingKept);

/// <summary>
/// Les règles de la synchronisation (US-022) : la dernière modification gagne. Fonctions pures, sans accès à la base.
/// </summary>
public static class SyncRules
{
    /// <summary>
    /// Écart toléré entre l'horloge de l'appareil et celle du serveur. Une date plus avancée est ramenée à l'heure du
    /// serveur : sans cela, un appareil dont l'horloge avance gagnerait tous les conflits, pour toujours.
    /// </summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>Décide du sort d'un changement face à la version du serveur (<c>null</c> s'il n'en a pas).</summary>
    public static SyncDecision Decide(SyncChange change, SyncRecord? existing, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(change);

        // Dates à la microseconde, comme la base : voir SyncTime.
        now = SyncTime.Normalize(now);
        change = change with
        {
            UpdatedAt = SyncTime.Normalize(change.UpdatedAt),
            DeletedAt = SyncTime.Normalize(change.DeletedAt),
            KnownUpdatedAt = SyncTime.Normalize(change.KnownUpdatedAt),
        };
        existing = existing is null
            ? null
            : existing with
            {
                UpdatedAt = SyncTime.Normalize(existing.UpdatedAt),
                DeletedAt = SyncTime.Normalize(existing.DeletedAt),
            };

        var (incoming, adjusted) = ClampToNow(change, now);
        var applied = adjusted ? SyncOutcome.Superseded : SyncOutcome.Applied;

        if (existing is null)
        {
            return new SyncDecision(applied, ToRecord(incoming), null);
        }

        if (incoming.UpdatedAt > existing.UpdatedAt)
        {
            // L'appareil ignorait la version du serveur : deux appareils ont modifié l'entité chacun de leur côté.
            var concurrent = incoming.KnownUpdatedAt != existing.UpdatedAt;
            return new SyncDecision(
                applied,
                ToRecord(incoming),
                concurrent ? new SyncDiscard(existing.UpdatedAt, existing.Payload, IncomingKept: true) : null);
        }

        if (incoming.UpdatedAt == existing.UpdatedAt && SameContent(incoming, existing))
        {
            // Un envoi rejoué (réponse perdue, nouvel essai) : déjà enregistré, aucun doublon.
            return new SyncDecision(SyncOutcome.Duplicate, null, null);
        }

        // Plus ancienne, ou de même date mais différente : le serveur garde la sienne (même règle partout, donc tous
        // les appareils finissent avec la même version).
        return new SyncDecision(
            SyncOutcome.Superseded,
            null,
            new SyncDiscard(incoming.UpdatedAt, incoming.Payload, IncomingKept: false));
    }

    private static (SyncChange Change, bool Adjusted) ClampToNow(SyncChange change, DateTimeOffset now)
    {
        var limit = now + MaxClockSkew;
        if (change.UpdatedAt <= limit && (change.DeletedAt is null || change.DeletedAt <= limit))
        {
            return (change, false);
        }

        var updatedAt = change.UpdatedAt > limit ? now : change.UpdatedAt;
        var deletedAt = change.DeletedAt > limit ? now : change.DeletedAt;

        // Le contenu doit dire la même chose que les dates : l'appareil l'adoptera tel quel.
        var payload = JsonNode.Parse(change.Payload.GetRawText())!.AsObject();
        payload["updatedAt"] = updatedAt.ToString("O");
        if (deletedAt is not null)
        {
            payload["deletedAt"] = deletedAt.Value.ToString("O");
        }

        using var document = JsonDocument.Parse(payload.ToJsonString());
        return (change with
        {
            UpdatedAt = updatedAt,
            DeletedAt = deletedAt,
            Payload = document.RootElement.Clone(),
        }, true);
    }

    private static SyncRecord ToRecord(SyncChange change) =>
        new(change.Store, change.Id, change.UpdatedAt, change.DeletedAt, change.Payload, Version: 0);

    private static bool SameContent(SyncChange incoming, SyncRecord existing) =>
        incoming.DeletedAt == existing.DeletedAt
        && JsonNode.DeepEquals(
            JsonNode.Parse(incoming.Payload.GetRawText()),
            JsonNode.Parse(existing.Payload.GetRawText()));
}
