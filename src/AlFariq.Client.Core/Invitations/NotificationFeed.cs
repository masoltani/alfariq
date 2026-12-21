using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Application.Notifications;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Invitations;

/// <summary>
/// <see cref="INotificationFeed"/> : lit les notifications sur le serveur et en garde une copie dans le magasin
/// technique de l'appareil, sous l'identifiant du compte (jamais synchronisé, jamais lu par un autre compte).
/// </summary>
public sealed class NotificationFeed : INotificationFeed
{
    private readonly IInvitationService _invitations;
    private readonly IDocumentStore _store;
    private readonly IAccountService _account;
    private int _unread;
    private string? _unreadFor;

    public NotificationFeed(IInvitationService invitations, IDocumentStore store, IAccountService account)
    {
        _invitations = invitations;
        _store = store;
        _account = account;
    }

    public event Action? Changed;

    // Le badge d'un compte ne s'affiche pas pour un autre compte sur le même appareil.
    public int Unread => _unreadFor is not null && _unreadFor == UserId ? _unread : 0;

    private string? UserId => _account.Session is { UserId: { Length: > 0 } userId } ? userId : null;

    public async Task<SharedResult<NotificationList>> RefreshAsync(CancellationToken cancellationToken = default)
    {
        var result = await _invitations.ListNotificationsAsync(cancellationToken);
        if (result.Succeeded)
        {
            await SaveAsync(result.Value!);
            SetUnread(result.Value!.Unread);
            return SharedResult<NotificationList>.Success(result.Value!);
        }

        return await FallbackAsync(result.Problem!.Value);
    }

    public async Task RefreshUnreadAsync(CancellationToken cancellationToken = default)
    {
        if (UserId is null)
        {
            return;
        }

        var result = await _invitations.UnreadNotificationsAsync(cancellationToken);
        if (result.Succeeded)
        {
            SetUnread(result.Value);
        }
        else if (await LoadAsync() is { } cached)
        {
            // Hors ligne : le badge garde ce qu'on savait.
            SetUnread(cached.Unread);
        }
    }

    public async Task<SharedResult<NotificationList>> MarkReadAsync(
        IReadOnlyList<Guid>? ids, CancellationToken cancellationToken = default)
    {
        var result = await _invitations.MarkNotificationsReadAsync(ids, cancellationToken);
        if (!result.Succeeded)
        {
            return SharedResult<NotificationList>.Failure(result.Problem!.Value);
        }

        await SaveAsync(result.Value!);
        SetUnread(result.Value!.Unread);
        return SharedResult<NotificationList>.Success(result.Value!);
    }

    private void SetUnread(int value)
    {
        var userId = UserId;
        if (userId is null || (_unreadFor == userId && _unread == value))
        {
            return;
        }

        _unreadFor = userId;
        _unread = value;
        Changed?.Invoke();
    }

    // Les problèmes de réseau ou de serveur n'effacent rien : on montre ce qu'on avait, signalé comme tel.
    private async Task<SharedResult<NotificationList>> FallbackAsync(InvitationProblem problem)
    {
        if (problem is InvitationProblem.Offline or InvitationProblem.Server or InvitationProblem.TooMany
            or InvitationProblem.Unauthorized or InvitationProblem.Unavailable
            && await LoadAsync() is { } cached)
        {
            return SharedResult<NotificationList>.Success(cached, fromCache: true);
        }

        return SharedResult<NotificationList>.Failure(problem);
    }

    private string? Key => UserId is { } userId ? $"notifications:{userId}" : null;

    private async Task<NotificationList?> LoadAsync()
    {
        if (Key is not { } key)
        {
            return null;
        }

        try
        {
            var json = await _store.GetAsync(LocalSchema.MetaStore, key);
            return json is null ? null : LocalJson.Deserialize<NotificationList>(json);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // Garder une copie est un confort : si le stockage refuse, la lecture réussie reste valable.
    private async Task SaveAsync(NotificationList list)
    {
        if (Key is not { } key)
        {
            return;
        }

        try
        {
            await _store.PutAsync(LocalSchema.MetaStore, key, LocalJson.Serialize(list));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Pas de copie locale cette fois.
        }
    }
}
