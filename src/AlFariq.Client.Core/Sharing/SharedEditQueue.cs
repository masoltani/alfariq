using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Application.Sharing;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Sharing;

/// <summary>
/// <see cref="ISharedEditQueue"/> dans le magasin technique de l'appareil, sous le compte : jamais synchronisée.
/// Les envois sont sérialisés : deux déclenchements simultanés (retour du réseau, ouverture d'un écran) n'envoient
/// pas deux fois la même modification.
/// </summary>
public sealed class SharedEditQueue : ISharedEditQueue
{
    private readonly IInvitationService _invitations;
    private readonly IDocumentStore _store;
    private readonly IAccountService _account;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SharedEditQueue(
        IInvitationService invitations, IDocumentStore store, IAccountService account, TimeProvider clock)
    {
        _invitations = invitations;
        _store = store;
        _account = account;
        _clock = clock;
    }

    public event Action? Changed;

    private string? Key => _account.Session is { UserId: { Length: > 0 } userId } ? $"shared-edits:{userId}" : null;

    public async Task<IReadOnlyList<QueuedEdit>> ListAsync(RosterTarget target, CancellationToken cancellationToken = default) =>
        (await LoadAsync()).Where(edit => edit.TargetId == target.Id && edit.IsOwner == target.IsOwner).ToList();

    public async Task EnqueueAsync(QueuedEdit edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var queue = await LoadAsync();
            edit.QueuedAt = _clock.GetUtcNow();
            edit.Refused = null;
            if (edit.ItemId is { } item
                && edit.Kind is QueuedEditKind.RosterUpdate or QueuedEditKind.RosterRemove
                    or QueuedEditKind.FixtureUpdate or QueuedEditKind.FixtureRemove)
            {
                // Une seule modification en attente par ligne : la dernière, avec la version lue la plus ancienne
                // (c'est celle que le serveur connaît).
                var earlier = queue.FirstOrDefault(other =>
                    other.ItemId == item && other.IsOwner == edit.IsOwner && other.TargetId == edit.TargetId
                    && other.IsRoster == edit.IsRoster && other.Refused is null);
                if (earlier is not null)
                {
                    edit.ExpectedVersion = earlier.ExpectedVersion;
                    queue.Remove(earlier);
                }
            }

            queue.Add(edit);
            await SaveAsync(queue);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
    }

    public async Task<int> FlushAsync(CancellationToken cancellationToken = default)
    {
        if (Key is null || !_invitations.IsAvailable || !_invitations.IsSignedIn)
        {
            return 0;
        }

        var sent = 0;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var queue = await LoadAsync();
            foreach (var edit in queue.Where(edit => edit.Refused is null).ToList())
            {
                var problem = await SendAsync(edit, cancellationToken);
                if (problem is null)
                {
                    queue.Remove(edit);
                    sent++;
                }
                else if (problem is InvitationProblem.Offline or InvitationProblem.Unavailable
                    or InvitationProblem.Unauthorized or InvitationProblem.TooMany or InvitationProblem.Server)
                {
                    // Le réseau ou la session ne permettent pas d'envoyer : on réessaiera, dans le même ordre.
                    break;
                }
                else
                {
                    edit.Refused = problem;
                }
            }

            await SaveAsync(queue);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
        return sent;
    }

    public async Task DiscardAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var queue = await LoadAsync();
            if (queue.RemoveAll(edit => edit.Id == id) > 0)
            {
                await SaveAsync(queue);
            }
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
    }

    private async Task<InvitationProblem?> SendAsync(QueuedEdit edit, CancellationToken cancellationToken)
    {
        var target = edit.Target;
        var player = new RosterEditRequest(edit.Name ?? string.Empty, edit.PositionCode, edit.ExpectedVersion);
        var match = new FixtureEditRequest(
            edit.StartsAt ?? default, edit.Location, edit.PlayersPerSide, edit.ExpectedVersion);
        var item = edit.ItemId ?? Guid.Empty;
        return edit.Kind switch
        {
            QueuedEditKind.RosterAdd => (await _invitations.AddRosterMemberAsync(target, player, cancellationToken)).Problem,
            QueuedEditKind.RosterUpdate => (await _invitations.UpdateRosterMemberAsync(target, item, player, cancellationToken)).Problem,
            QueuedEditKind.RosterRemove => (await _invitations.RemoveRosterMemberAsync(target, item, edit.ExpectedVersion, cancellationToken)).Problem,
            QueuedEditKind.FixtureAdd => (await _invitations.AddFixtureAsync(target, match, cancellationToken)).Problem,
            QueuedEditKind.FixtureUpdate => (await _invitations.UpdateFixtureAsync(target, item, match, cancellationToken)).Problem,
            _ => (await _invitations.RemoveFixtureAsync(target, item, edit.ExpectedVersion, cancellationToken)).Problem,
        };
    }

    private async Task<List<QueuedEdit>> LoadAsync()
    {
        if (Key is not { } key)
        {
            return [];
        }

        try
        {
            var json = await _store.GetAsync(LocalSchema.MetaStore, key);
            return json is null ? [] : LocalJson.Deserialize<List<QueuedEdit>>(json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return [];
        }
    }

    private async Task SaveAsync(List<QueuedEdit> queue)
    {
        if (Key is { } key)
        {
            await _store.PutAsync(LocalSchema.MetaStore, key, LocalJson.Serialize(queue));
        }
    }
}
