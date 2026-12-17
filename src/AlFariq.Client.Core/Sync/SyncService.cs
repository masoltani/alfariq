using System.Text.Json;
using System.Text.Json.Nodes;
using AlFariq.Application;
using AlFariq.Application.Auth;
using AlFariq.Application.Sync;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;
using Microsoft.JSInterop;

namespace AlFariq.Client.Core.Sync;

/// <summary>
/// La synchronisation de l'appareil avec le compte (US-022).
/// </summary>
/// <remarks>
/// Pas de file d'attente à part : une entité est « à envoyer » quand sa date de modification diffère de celle que le
/// serveur a confirmée (<see cref="SyncSnapshot.Acks"/>). C'est ce qui rend l'envoi fiable (rien ne se perd si
/// l'appli ferme entre l'écriture et l'envoi) et idempotent (rejouer donne le même état). Les éléments partent de
/// la modification la plus ancienne à la plus récente, par lots. Les conflits suivent « la dernière modification
/// gagne » : à date égale, la version du serveur l'emporte, partout.
/// </remarks>
public sealed class SyncService : ISyncService, IDisposable
{
    /// <summary>Entités envoyées par requête.</summary>
    public const int BatchSize = 100;

    private const int MaxRounds = 50;
    private const int MaxJournal = 50;

    private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan PollEvery = TimeSpan.FromMinutes(3);

    private readonly IDocumentStore _store;
    private readonly SyncStateStore _state;
    private readonly SyncApiClient _api;
    private readonly IAccountService _account;
    private readonly SyncOptions _options;
    private readonly LocalChanges _changes;
    private readonly TimeProvider _clock;
    private readonly IProfileMerger? _profiles;
    private readonly SemaphoreSlim _running = new(1, 1);

    private ITimer? _debounceTimer;
    private ITimer? _pollTimer;
    private bool _initialized;
    private bool _again;
    private string? _lastUserId;

    public SyncService(
        IDocumentStore store,
        SyncStateStore state,
        SyncApiClient api,
        IAccountService account,
        SyncOptions options,
        LocalChanges changes,
        TimeProvider clock,
        IProfileMerger? profiles = null)
    {
        _store = store;
        _state = state;
        _api = api;
        _account = account;
        _options = options;
        _changes = changes;
        _clock = clock;
        _profiles = profiles;
    }

    public SyncStatus Status { get; private set; } = SyncStatus.Disabled;

    public event Action? Changed;

    private bool IsEnabled => _options.IsConfigured && _account.Session is not null;

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _lastUserId = _account.Session?.UserId;
        _account.Changed += OnAccountChanged;
        _changes.Changed += OnLocalChanged;
        _debounceTimer = _clock.CreateTimer(
            _ => StartSync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _pollTimer = _clock.CreateTimer(_ => StartSync(), null, PollEvery, PollEvery);

        await SyncNowAsync();
    }

    public async Task SyncNowAsync()
    {
        if (!IsEnabled)
        {
            Set(SyncStatus.Disabled);
            return;
        }

        // Déjà en cours : la ronde en cours recommencera une fois pour prendre en compte ce qui vient de changer.
        if (!await _running.WaitAsync(0))
        {
            _again = true;
            return;
        }

        try
        {
            do
            {
                _again = false;
                await RunAsync();
            }
            while (_again && IsEnabled && Status.State is not SyncState.Error);
        }
        finally
        {
            _running.Release();
        }
    }

    public async Task AttachLocalDataAsync()
    {
        if (await DecideAsync((snapshot, offer) => snapshot.UserId = offer.UserId))
        {
            await SyncNowAsync();
        }
    }

    public async Task PostponeAttachAsync()
    {
        if (await DecideAsync((snapshot, offer) => snapshot.PostponedUserId = offer.UserId)
            && Status.Offer is { } offer)
        {
            Set(Status with { Offer = offer with { Postponed = true } });
        }
    }

    public void AcknowledgeRemoteChanges()
    {
        if (Status.HasRemoteChanges)
        {
            Set(Status with { HasRemoteChanges = false });
        }
    }

    public void Dispose()
    {
        _account.Changed -= OnAccountChanged;
        _changes.Changed -= OnLocalChanged;
        _debounceTimer?.Dispose();
        _pollTimer?.Dispose();
        _running.Dispose();
    }

    private void StartSync() => _ = SyncNowAsync();

    // Enregistre la réponse à la proposition, sans chevaucher une synchronisation. Sans effet si le compte a changé
    // depuis que la proposition a été affichée.
    private async Task<bool> DecideAsync(Action<SyncSnapshot, AttachOffer> decide)
    {
        await _running.WaitAsync();
        try
        {
            if (Status.Offer is not { } offer || offer.UserId != _account.Session?.UserId)
            {
                return false;
            }

            var snapshot = await _state.LoadAsync();
            decide(snapshot, offer);
            await _state.SaveAsync(snapshot);
            return true;
        }
        finally
        {
            _running.Release();
        }
    }

    private void OnAccountChanged()
    {
        // Le jeton se renouvelle toutes les heures : on ne synchronise qu'à la connexion ou à la déconnexion.
        var userId = _account.Session?.UserId;
        if (userId == _lastUserId)
        {
            return;
        }

        _lastUserId = userId;
        _ = SyncNowAsync();
    }

    private void OnLocalChanged()
    {
        if (!IsEnabled)
        {
            return;
        }

        _ = ShowPendingAsync();
        _debounceTimer?.Change(Debounce, Timeout.InfiniteTimeSpan);
    }

    // Une modification vient d'être faite : l'indicateur passe tout de suite à « en attente ».
    private async Task ShowPendingAsync()
    {
        try
        {
            var snapshot = await _state.LoadAsync();
            var pending = (await ReadLocalAsync(snapshot)).Count(document => document.IsDirty);
            if (Status.State is not (SyncState.Syncing or SyncState.Error or SyncState.AwaitingAttach))
            {
                Set(Status with
                {
                    State = pending > 0 ? SyncState.Pending : SyncState.Synced,
                    Pending = pending,
                });
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or JSException)
        {
            // L'indicateur reste tel quel ; la prochaine synchronisation le corrigera.
        }
    }

    private async Task RunAsync()
    {
        try
        {
            var snapshot = await _state.LoadAsync();
            if (!await ClaimDeviceAsync(snapshot))
            {
                return;
            }

            Set(Status with { State = SyncState.Syncing, Problem = SyncProblem.None, Offer = null });

            var remoteChanged = false;
            var complete = false;
            for (var round = 0; round < MaxRounds; round++)
            {
                var token = await _account.GetAccessTokenAsync();
                if (token is null)
                {
                    // Déconnecté, ou jeton expiré sans réseau pour le renouveler : on réessaiera au retour du réseau.
                    var state = _account.Session is null ? SyncState.Disabled : SyncState.Offline;
                    await FinishAsync(snapshot, state, SyncProblem.None, remoteChanged);
                    return;
                }

                var local = await ReadLocalAsync(snapshot);
                var pending = local
                    .Where(document => document.IsDirty)
                    .OrderBy(document => document.UpdatedAt)
                    .ThenBy(document => document.Id)
                    .Take(BatchSize)
                    .ToList();

                var call = await _api.SyncAsync(
                    token,
                    new SyncRequest(snapshot.DeviceId, snapshot.Cursor, pending.Select(ToChange).ToList()));

                if (call.Response is not { } response)
                {
                    var state = call.Offline ? SyncState.Offline : SyncState.Error;
                    await FinishAsync(snapshot, state, call.Problem ?? SyncProblem.None, remoteChanged);
                    return;
                }

                remoteChanged |= await ApplyAsync(snapshot, pending, response);
                snapshot.LastSyncAt = _clock.GetUtcNow();
                await _state.SaveAsync(snapshot);

                if (!response.HasMore && pending.Count < BatchSize)
                {
                    complete = true;
                    break;
                }
            }

            // US-024 : une fois tout reçu, deux profils de la même personne n'en font plus qu'un. La fusion est une
            // modification locale ordinaire : elle part à la synchronisation suivante.
            if (complete && _profiles is not null)
            {
                remoteChanged |= await _profiles.MergeAsync();
            }

            await FinishAsync(snapshot, null, SyncProblem.None, remoteChanged);
        }
        catch (Exception exception) when (
            exception is JsonException or InvalidOperationException or KeyNotFoundException or JSException)
        {
            Set(Status with { State = SyncState.Error, Problem = SyncProblem.Unexpected, Offer = null });
        }
    }

    // Vrai si l'on peut échanger avec le serveur ; sinon l'état dit pourquoi. Un appareil sans données est rattaché
    // d'office ; avec des données, il faut l'accord de l'utilisateur (US-023) : d'ici là, rien ne part ni n'arrive,
    // pour ne pas mélanger les données de deux personnes.
    private async Task<bool> ClaimDeviceAsync(SyncSnapshot snapshot)
    {
        if (_account.Session?.UserId is not { } userId)
        {
            Set(SyncStatus.Disabled);
            return false;
        }

        if (snapshot.UserId == userId)
        {
            return true;
        }

        if (snapshot.UserId is not null)
        {
            await FinishAsync(snapshot, SyncState.Error, SyncProblem.OtherAccount, false);
            return false;
        }

        var active = (await ReadLocalAsync(snapshot)).Where(document => document.DeletedAt is null).ToList();
        if (active.Count == 0)
        {
            // Enregistré tout de suite : ce qui sera créé ensuite appartient à ce compte, même si l'échange échoue.
            snapshot.UserId = userId;
            await _state.SaveAsync(snapshot);
            return true;
        }

        Set(new SyncStatus(SyncState.AwaitingAttach, 0, null, SyncProblem.None, 0, false)
        {
            Offer = new AttachOffer(
                userId,
                active.Count(document => document.Store == SyncStores.Players),
                active.Count(document => document.Store == SyncStores.Matches),
                snapshot.PostponedUserId == userId),
        });
        return false;
    }

    private async Task FinishAsync(SyncSnapshot snapshot, SyncState? forced, SyncProblem problem, bool remoteChanged)
    {
        if (forced == SyncState.Disabled)
        {
            Set(SyncStatus.Disabled);
            return;
        }

        var pending = (await ReadLocalAsync(snapshot)).Count(document => document.IsDirty);
        var state = forced ?? (pending > 0 ? SyncState.Pending : SyncState.Synced);
        Set(new SyncStatus(
            state,
            pending,
            snapshot.LastSyncAt,
            problem,
            snapshot.Journal.Count,
            Status.HasRemoteChanges || remoteChanged));
    }

    private void Set(SyncStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    // Les documents de tous les magasins synchronisés, chacun avec sa date et son état « à envoyer ».
    private async Task<List<LocalDocument>> ReadLocalAsync(SyncSnapshot snapshot)
    {
        var documents = new List<LocalDocument>();
        foreach (var store in SyncStores.All)
        {
            foreach (var json in await _store.GetAllAsync(store))
            {
                if (LocalDocument.TryRead(store, json, snapshot.Acks) is { } document)
                {
                    documents.Add(document);
                }
            }
        }

        return documents;
    }

    private static SyncChange ToChange(LocalDocument document)
    {
        using var parsed = JsonDocument.Parse(document.Json);
        return new SyncChange(
            document.Store,
            document.Id,
            document.UpdatedAt,
            document.DeletedAt,
            parsed.RootElement.Clone(),
            document.Acked);
    }

    // Applique la réponse : d'abord le sort des changements envoyés, puis ce que les autres appareils ont modifié.
    private async Task<bool> ApplyAsync(SyncSnapshot snapshot, List<LocalDocument> sent, SyncResponse response)
    {
        if (response.Reset)
        {
            // Le serveur a perdu ses données (base restaurée ou vidée) : tout ce qui est ici est à renvoyer.
            snapshot.Acks.Clear();
        }

        var remoteChanged = false;
        for (var i = 0; i < response.Results.Count && i < sent.Count; i++)
        {
            var result = response.Results[i];
            var document = sent[i];
            if (result.Store != document.Store || result.Id != document.Id)
            {
                continue;
            }

            if (result.Outcome != SyncOutcome.Superseded || result.Current is null)
            {
                snapshot.Acks[SyncSnapshot.Key(document.Store, document.Id)] = document.UpdatedAt;
                continue;
            }

            // Le serveur garde une autre version : la nôtre est écartée, sauf si elle a encore changé entre-temps.
            remoteChanged |= await AdoptAsync(snapshot, result.Current, document.UpdatedAt, journal: true);
        }

        foreach (var record in response.Changes)
        {
            remoteChanged |= await ApplyRemoteAsync(snapshot, record);
        }

        snapshot.Cursor = response.Cursor;
        return remoteChanged;
    }

    private async Task<bool> ApplyRemoteAsync(SyncSnapshot snapshot, SyncRecord record)
    {
        var gate = StoreGates.For(record.Store);
        await gate.WaitAsync();
        try
        {
            var key = SyncSnapshot.Key(record.Store, record.Id);
            var remoteUpdatedAt = SyncTime.Normalize(record.UpdatedAt);
            var localJson = await _store.GetAsync(record.Store, LocalJson.Key(record.Id));

            if (localJson is null)
            {
                await _store.PutAsync(record.Store, LocalJson.Key(record.Id), record.Payload.GetRawText());
                snapshot.Acks[key] = remoteUpdatedAt;
                return true;
            }

            var localUpdatedAt = LocalDocument.UpdatedAtOf(localJson);
            var isDirty = !snapshot.Acks.TryGetValue(key, out var acked) || acked != localUpdatedAt;

            if (!isDirty && remoteUpdatedAt == localUpdatedAt)
            {
                // Notre propre envoi qui revient : déjà à jour.
                return false;
            }

            if (isDirty && remoteUpdatedAt < localUpdatedAt)
            {
                // Modifié ici plus récemment : la version de l'appareil gagne. On retient celle du serveur, pour que
                // l'envoi suivant ne soit pas pris pour un écrasement à l'aveugle.
                snapshot.Acks[key] = remoteUpdatedAt;
                return false;
            }

            if (isDirty && remoteUpdatedAt == localUpdatedAt && SameContent(localJson, record.Payload))
            {
                snapshot.Acks[key] = remoteUpdatedAt;
                return false;
            }

            if (isDirty)
            {
                AddJournal(snapshot, record.Store, record.Id, localUpdatedAt);
            }

            await _store.PutAsync(record.Store, LocalJson.Key(record.Id), record.Payload.GetRawText());
            snapshot.Acks[key] = remoteUpdatedAt;
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<bool> AdoptAsync(
        SyncSnapshot snapshot, SyncRecord current, DateTimeOffset sentUpdatedAt, bool journal)
    {
        var gate = StoreGates.For(current.Store);
        await gate.WaitAsync();
        try
        {
            var key = SyncSnapshot.Key(current.Store, current.Id);
            var remoteUpdatedAt = SyncTime.Normalize(current.UpdatedAt);
            var localJson = await _store.GetAsync(current.Store, LocalJson.Key(current.Id));
            var localUpdatedAt = localJson is null ? (DateTimeOffset?)null : LocalDocument.UpdatedAtOf(localJson);

            // Modifié sur l'appareil depuis l'envoi : cette nouvelle modification partira au prochain tour.
            snapshot.Acks[key] = remoteUpdatedAt;
            if (localUpdatedAt is not null && localUpdatedAt != sentUpdatedAt)
            {
                return false;
            }

            await _store.PutAsync(current.Store, LocalJson.Key(current.Id), current.Payload.GetRawText());
            if (journal)
            {
                AddJournal(snapshot, current.Store, current.Id, sentUpdatedAt);
            }

            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    private void AddJournal(SyncSnapshot snapshot, string store, Guid id, DateTimeOffset lostUpdatedAt)
    {
        snapshot.Journal.Add(
            new SyncJournalEntry(_clock.GetUtcNow(), store, id, SyncJournalEntry.KeptRemote, lostUpdatedAt));
        if (snapshot.Journal.Count > MaxJournal)
        {
            snapshot.Journal.RemoveRange(0, snapshot.Journal.Count - MaxJournal);
        }
    }

    private static bool SameContent(string localJson, JsonElement remote) =>
        JsonNode.DeepEquals(JsonNode.Parse(localJson), JsonNode.Parse(remote.GetRawText()));

    /// <summary>Un document local, lu pour la synchronisation.</summary>
    private sealed record LocalDocument(
        string Store,
        Guid Id,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? DeletedAt,
        string Json,
        DateTimeOffset? Acked)
    {
        public bool IsDirty => Acked != UpdatedAt;

        public static LocalDocument? TryRead(
            string store, string json, IReadOnlyDictionary<string, DateTimeOffset> acks)
        {
            try
            {
                using var parsed = JsonDocument.Parse(json);
                var root = parsed.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("id", out var idElement)
                    || !Guid.TryParse(idElement.GetString(), out var id))
                {
                    return null;
                }

                var updatedAt = DateOf(root, "updatedAt") ?? DateTimeOffset.MinValue;
                DateTimeOffset? acked = acks.TryGetValue(SyncSnapshot.Key(store, id), out var value) ? value : null;
                return new LocalDocument(store, id, updatedAt, DateOf(root, "deletedAt"), json, acked);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public static DateTimeOffset UpdatedAtOf(string json)
        {
            try
            {
                using var parsed = JsonDocument.Parse(json);
                return DateOf(parsed.RootElement, "updatedAt") ?? DateTimeOffset.MinValue;
            }
            catch (JsonException)
            {
                return DateTimeOffset.MinValue;
            }
        }

        private static DateTimeOffset? DateOf(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            && value.TryGetDateTimeOffset(out var date)
                ? SyncTime.Normalize(date)
                : null;
    }
}
