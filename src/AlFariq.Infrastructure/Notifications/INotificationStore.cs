using AlFariq.Domain;

namespace AlFariq.Infrastructure;

/// <summary>Une notification, telle que la base la garde.</summary>
public sealed record NotificationRecord(
    Guid Id,
    Guid UserId,
    NotificationType Type,
    InvitationTarget Target,
    Guid TargetId,
    Guid? InvitationId,
    string Title,
    string? Actor,
    RsvpResponse? Response,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

/// <summary>Là où le serveur garde les notifications de chaque personne (US-031).</summary>
public interface INotificationStore
{
    /// <summary>Ajoute des notifications ; chaque personne n'en garde que les plus récentes.</summary>
    Task AddAsync(IReadOnlyCollection<NotificationRecord> notifications, CancellationToken cancellationToken);

    /// <summary>Les notifications de cette personne, les plus récentes d'abord, au plus <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<NotificationRecord>> ListAsync(Guid userId, int limit, CancellationToken cancellationToken);

    /// <summary>Le nombre de notifications non lues de cette personne.</summary>
    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Marque comme lues les notifications données (sans identifiant : toutes) ; celles d'un autre compte sont ignorées.
    /// Rend le nombre de notifications qui viennent de passer à « lue ».
    /// </summary>
    Task<int> MarkReadAsync(
        Guid userId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Supprime les notifications de cette personne plus anciennes que <paramref name="before"/>.</summary>
    Task<int> PurgeAsync(Guid userId, DateTimeOffset before, CancellationToken cancellationToken);
}
