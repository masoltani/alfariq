using System.Text.Json;
using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api;

/// <summary>La requête de synchronisation est invalide (renvoyée en 400).</summary>
public sealed class SyncRequestException : Exception
{
    public SyncRequestException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// La synchronisation d'un compte (US-022) : enregistre les changements d'un appareil, puis lui rend ce que les autres
/// appareils ont modifié. Un seul appel fait les deux, ce qui limite les allers-retours d'un serveur qui s'endort.
/// </summary>
public sealed class SyncService
{
    /// <summary>Changements acceptés par requête.</summary>
    public const int MaxChanges = 200;

    /// <summary>Taille maximale d'une entité en JSON, en caractères.</summary>
    public const int MaxPayloadLength = 64 * 1024;

    /// <summary>Enregistrements rendus par requête ; si besoin, l'appareil redemande aussitôt la suite.</summary>
    public const int PageSize = 500;

    private const int MaxDeviceIdLength = 64;

    private readonly ISyncStore _store;
    private readonly TimeProvider _clock;
    private readonly ILogger<SyncService> _logger;

    public SyncService(ISyncStore store, TimeProvider clock, ILogger<SyncService> logger)
    {
        _store = store;
        _clock = clock;
        _logger = logger;
    }

    /// <exception cref="SyncRequestException">La requête est invalide.</exception>
    public async Task<SyncResponse> SyncAsync(Guid userId, SyncRequest request, CancellationToken cancellationToken)
    {
        Validate(request);

        var results = new List<SyncResult>(request.Changes.Count);
        if (request.Changes.Count > 0)
        {
            await using var work = await _store.BeginWriteAsync(userId, cancellationToken);
            var version = work.LastVersion;
            var now = _clock.GetUtcNow();

            foreach (var change in request.Changes)
            {
                var existing = await work.FindAsync(change.Store, change.Id, cancellationToken);
                var decision = SyncRules.Decide(change, existing, now);

                SyncRecord? written = null;
                if (decision.Store is { } toStore)
                {
                    written = toStore with { Version = ++version };
                    await work.SaveAsync(written, request.DeviceId, cancellationToken);
                }

                if (decision.Discarded is { } discarded)
                {
                    var kept = discarded.IncomingKept ? SyncConflict.KeptIncoming : SyncConflict.KeptStored;
                    var keptUpdatedAt = (written ?? existing)!.UpdatedAt;
                    await work.AddConflictAsync(
                        new SyncConflict(
                            userId,
                            change.Store,
                            change.Id,
                            request.DeviceId,
                            now,
                            kept,
                            keptUpdatedAt,
                            discarded.UpdatedAt,
                            discarded.Payload),
                        cancellationToken);
                    _logger.LogInformation(
                        "Conflit de synchronisation sur {Store}/{RecordId} (appareil {DeviceId}) : {Kept} gardée",
                        change.Store,
                        change.Id,
                        request.DeviceId,
                        kept);
                }

                results.Add(new SyncResult(
                    change.Store,
                    change.Id,
                    decision.Outcome,
                    decision.Outcome == SyncOutcome.Superseded ? written ?? existing : null));
            }

            await work.CommitAsync(version, cancellationToken);
        }

        var page = await _store.ReadSinceAsync(userId, request.Cursor, PageSize, cancellationToken);
        var reset = request.Cursor > page.LastVersion;
        if (reset)
        {
            // Le serveur est « en retard » sur l'appareil (base restaurée ou vidée) : on repart du début.
            page = await _store.ReadSinceAsync(userId, 0, PageSize, cancellationToken);
        }

        var cursor = page.Records.Count > 0 ? page.Records[^1].Version : reset ? 0 : request.Cursor;
        return new SyncResponse(results, page.Records, cursor, page.HasMore, reset);
    }

    private static void Validate(SyncRequest? request)
    {
        if (request is null || request.Changes is null)
        {
            throw new SyncRequestException("La requête est vide.");
        }

        if (string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length > MaxDeviceIdLength)
        {
            throw new SyncRequestException("L'identifiant d'appareil est absent ou trop long.");
        }

        if (request.Cursor < 0)
        {
            throw new SyncRequestException("Le curseur est négatif.");
        }

        if (request.Changes.Count > MaxChanges)
        {
            throw new SyncRequestException($"Au plus {MaxChanges} changements par requête.");
        }

        foreach (var change in request.Changes)
        {
            if (change is null || !SyncStores.IsKnown(change.Store))
            {
                throw new SyncRequestException($"Magasin inconnu : « {change?.Store} ».");
            }

            if (change.Id == Guid.Empty)
            {
                throw new SyncRequestException("L'identifiant d'une entité ne peut pas être vide.");
            }

            if (change.Payload.ValueKind != JsonValueKind.Object
                || change.Payload.GetRawText().Length > MaxPayloadLength)
            {
                throw new SyncRequestException($"Le contenu de {change.Store}/{change.Id} est invalide ou trop gros.");
            }

            if (!change.Payload.TryGetProperty("id", out var id)
                || id.ValueKind != JsonValueKind.String
                || !Guid.TryParse(id.GetString(), out var payloadId)
                || payloadId != change.Id)
            {
                throw new SyncRequestException(
                    $"L'identifiant de {change.Store}/{change.Id} ne correspond pas à son contenu.");
            }
        }
    }
}
