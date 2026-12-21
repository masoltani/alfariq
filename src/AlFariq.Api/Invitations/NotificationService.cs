using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api;

/// <summary>
/// Les notifications d'une personne (US-031) : lire, marquer comme lues. Les créer est le travail de
/// <see cref="InvitationService"/>, qui sait ce qui vient de se passer. Pas de tâche planifiée : le serveur gratuit
/// s'endort, les notifications se lisent donc à la demande de l'appli.
/// </summary>
public sealed class NotificationService
{
    private const int PageSize = NotificationRules.MaxKept;

    private readonly INotificationStore _store;
    private readonly TimeProvider _clock;

    public NotificationService(INotificationStore store, TimeProvider clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>Les notifications de la personne, les plus récentes d'abord ; les trop anciennes sont supprimées.</summary>
    public async Task<NotificationList> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        await _store.PurgeAsync(userId, _clock.GetUtcNow().AddDays(-NotificationRules.KeptDays), cancellationToken);
        var items = await _store.ListAsync(userId, PageSize, cancellationToken);
        var unread = await _store.CountUnreadAsync(userId, cancellationToken);
        return new NotificationList(items.Select(ToContract).ToList(), unread);
    }

    /// <summary>Le nombre de non lues : de quoi afficher le badge sans tout charger.</summary>
    public Task<int> UnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        _store.CountUnreadAsync(userId, cancellationToken);

    /// <summary>Marque comme lues les notifications données, ou toutes si la liste est absente.</summary>
    /// <exception cref="InvitationRequestException"><c>invalid</c> : trop d'identifiants ou identifiant vide.</exception>
    public async Task<NotificationList> MarkReadAsync(
        Guid userId, MarkReadRequest request, CancellationToken cancellationToken)
    {
        if (request is null || request.Ids is { } ids && (ids.Count > NotificationRules.MaxKept || ids.Contains(Guid.Empty)))
        {
            throw new InvitationRequestException(400, "invalid", "Liste de notifications invalide.");
        }

        await _store.MarkReadAsync(userId, request.Ids, _clock.GetUtcNow(), cancellationToken);
        return await ListAsync(userId, cancellationToken);
    }

    private static AppNotification ToContract(NotificationRecord record) => new(
        record.Id,
        record.Type,
        record.Target,
        record.TargetId,
        record.InvitationId,
        record.Title,
        record.Actor,
        record.Response,
        record.CreatedAt,
        record.ReadAt is not null);
}
