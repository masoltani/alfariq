namespace AlFariq.Domain;

/// <summary>Ce qui s'est passé dans une équipe ou un match partagé (US-070, lot 1).</summary>
public enum JournalKind
{
    /// <summary>L'organisateur a publié la copie pour la première fois.</summary>
    Published,

    /// <summary>L'organisateur a republié la copie.</summary>
    Updated,

    /// <summary>L'organisateur a arrêté de partager.</summary>
    StoppedSharing,

    /// <summary>Quelqu'un est entré par un lien.</summary>
    MemberJoined,

    /// <summary>Quelqu'un s'est retiré.</summary>
    MemberLeft,

    /// <summary>Le propriétaire a changé le rôle d'un membre (<see cref="JournalEntry.SubjectName"/>, <see cref="JournalEntry.Value"/>).</summary>
    RoleChanged,

    /// <summary>Un lien d'invitation a été créé (<see cref="JournalEntry.Value"/> : le rôle qu'il donne, pour une équipe).</summary>
    LinkCreated,

    /// <summary>Un lien d'invitation a été révoqué.</summary>
    LinkRevoked,

    /// <summary>Un joueur a été ajouté à l'effectif partagé (<see cref="JournalEntry.SubjectName"/>).</summary>
    RosterAdded,

    /// <summary>Un joueur de l'effectif partagé a été modifié (nom ou poste).</summary>
    RosterChanged,

    /// <summary>Un joueur a été retiré de l'effectif partagé.</summary>
    RosterRemoved,

    /// <summary>Le propriétaire a repris l'effectif de son appareil : republier le remplace de nouveau.</summary>
    RosterReleased,

    /// <summary>Un match a été ajouté au calendrier partagé (<see cref="JournalEntry.Value"/> : son début, au format ISO).</summary>
    FixtureAdded,

    /// <summary>Un match du calendrier partagé a été modifié.</summary>
    FixtureChanged,

    /// <summary>Un match a été retiré du calendrier partagé.</summary>
    FixtureRemoved,

    /// <summary>Le propriétaire a repris le calendrier de son appareil.</summary>
    FixturesReleased,

    /// <summary>L'ancien propriétaire a supprimé son compte : un organisateur reprend l'équipe (US-032, <see cref="JournalEntry.SubjectName"/> : son nom).</summary>
    OwnerChanged,
}

/// <summary>Une ligne du journal.</summary>
/// <param name="ActorId">Qui a agi ; le client reconnaît le sien et écrit « toi ».</param>
/// <param name="ActorName">Son nom quand c'est un membre (celui qu'il a donné en entrant) ; vide pour le propriétaire.</param>
/// <param name="SubjectName">La personne concernée, quand ce n'est pas l'auteur (changement de rôle).</param>
/// <param name="Value">Une valeur courte : le rôle donné.</param>
public sealed record JournalEntry(
    Guid Id,
    JournalKind Kind,
    Guid ActorId,
    string? ActorName,
    string? SubjectName,
    string? Value,
    DateTimeOffset At);

/// <summary>Le journal, du plus récent au plus ancien.</summary>
public sealed record JournalList(IReadOnlyList<JournalEntry> Entries);

/// <summary>Les règles du journal.</summary>
public static class JournalRules
{
    /// <summary>Lignes gardées par équipe ou par match ; les plus anciennes sont retirées.</summary>
    public const int MaxEntries = 200;

    /// <summary>Jours de conservation.</summary>
    public const int RetentionDays = 90;

    /// <summary>Ce que voit un membre : les liens d'invitation ne regardent que le propriétaire.</summary>
    public static bool VisibleToMembers(JournalKind kind) => kind is not (JournalKind.LinkCreated or JournalKind.LinkRevoked);
}
