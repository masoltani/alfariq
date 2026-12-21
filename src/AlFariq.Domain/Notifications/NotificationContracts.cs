using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Ce qui s'est passé (US-031). Le texte affiché vient de l'appli, dans la langue de la personne.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<NotificationType>))]
public enum NotificationType
{
    /// <summary>Pour l'organisateur : quelqu'un est entré par un de ses liens.</summary>
    MemberJoined,

    /// <summary>Pour l'organisateur : un invité a répondu à son match.</summary>
    RsvpAnswered,

    /// <summary>Pour l'invité : il a quitté la liste d'attente et a une place.</summary>
    Promoted,

    /// <summary>Pour l'invité : son « peut-être » n'a pas été confirmé à temps, il est retiré.</summary>
    MaybeRemoved,

    /// <summary>Pour l'invité : la date ou le lieu du match a changé.</summary>
    MatchChanged,

    /// <summary>Pour l'invité : le match est annulé.</summary>
    MatchCancelled,
}

/// <summary>Une notification, telle que l'appli l'affiche.</summary>
/// <param name="Target">Équipe ou match concerné.</param>
/// <param name="TargetId">Son identifiant chez l'organisateur.</param>
/// <param name="InvitationId">
/// Le lien par lequel l'invité est entré : il mène à la page du match. Nul pour une notification destinée à l'organisateur.
/// </param>
/// <param name="Title">Le nom de l'équipe ou du match au moment de l'événement.</param>
/// <param name="Actor">La personne concernée (celle qui est entrée ou qui a répondu), pour l'organisateur.</param>
/// <param name="Response">La réponse donnée, pour <see cref="NotificationType.RsvpAnswered"/>.</param>
public sealed record AppNotification(
    Guid Id,
    NotificationType Type,
    InvitationTarget Target,
    Guid TargetId,
    Guid? InvitationId,
    string Title,
    string? Actor,
    RsvpResponse? Response,
    DateTimeOffset CreatedAt,
    bool IsRead);

/// <summary>Les notifications d'une personne, les plus récentes d'abord.</summary>
/// <param name="Unread">Le nombre de non lues, même au-delà de celles que la liste contient.</param>
public sealed record NotificationList(IReadOnlyList<AppNotification> Items, int Unread);

/// <summary>Le nombre de notifications non lues, pour le badge.</summary>
public sealed record UnreadCount(int Unread);

/// <summary>Marque des notifications comme lues ; sans identifiant, toutes.</summary>
public sealed record MarkReadRequest(IReadOnlyList<Guid>? Ids);

/// <summary>Les règles des notifications (US-031).</summary>
public static class NotificationRules
{
    /// <summary>Combien de notifications une personne garde ; les plus anciennes disparaissent.</summary>
    public const int MaxKept = 100;

    /// <summary>Au bout de combien de jours une notification disparaît.</summary>
    public const int KeptDays = 60;

    /// <summary>Pour qui est la notification : l'organisateur ou l'invité.</summary>
    public static bool ForOrganizer(NotificationType type) =>
        type is NotificationType.MemberJoined or NotificationType.RsvpAnswered;

    /// <summary>
    /// L'écran où mène la notification, relatif à la base de l'appli ; null si elle n'en a pas.
    /// L'organisateur va à son équipe ou son match ; l'invité à la page qu'il a rejointe.
    /// </summary>
    public static string? Route(AppNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (ForOrganizer(notification.Type))
        {
            return notification.Target == InvitationTarget.Team
                ? $"equipes/{notification.TargetId}"
                : $"matchs/{notification.TargetId}";
        }

        return notification.InvitationId is { } invitation
            ? notification.Target == InvitationTarget.Team ? $"adhesions/{invitation}" : $"adhesions/match/{invitation}"
            : null;
    }
}
