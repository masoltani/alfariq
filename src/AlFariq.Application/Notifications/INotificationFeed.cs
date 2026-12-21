using AlFariq.Application.Invitations;
using AlFariq.Domain;

namespace AlFariq.Application.Notifications;

/// <summary>
/// Mes notifications (US-031). Chaque lecture réussie est gardée sur l'appareil, sous l'identifiant du compte : sans
/// réseau, les dernières reçues restent visibles, et celles reçues entre-temps apparaissent à la lecture suivante.
/// </summary>
public interface INotificationFeed
{
    /// <summary>Le nombre de non lues, tel qu'on le sait ; 0 sans compte connecté.</summary>
    int Unread { get; }

    /// <summary>Levé quand <see cref="Unread"/> change.</summary>
    event Action? Changed;

    /// <summary>Mes notifications ; les dernières reçues si le serveur ne répond pas.</summary>
    Task<SharedResult<NotificationList>> RefreshAsync(CancellationToken cancellationToken = default);

    /// <summary>Remet le badge à jour sans charger la liste ; garde la dernière valeur connue si le serveur ne répond pas.</summary>
    Task RefreshUnreadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Marque des notifications comme lues, ou toutes si <paramref name="ids"/> est nul. Il faut le réseau : rien n'est
    /// mis en attente.
    /// </summary>
    Task<SharedResult<NotificationList>> MarkReadAsync(
        IReadOnlyList<Guid>? ids, CancellationToken cancellationToken = default);
}
