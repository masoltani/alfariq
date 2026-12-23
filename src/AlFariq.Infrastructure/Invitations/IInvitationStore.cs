using AlFariq.Domain;

namespace AlFariq.Infrastructure;

/// <summary>Un lien d'invitation tel que la base le garde : l'empreinte du jeton, jamais le jeton.</summary>
public sealed record InvitationRecord(
    Guid Id,
    Guid OwnerId,
    string TokenHash,
    InvitationTarget Target,
    Guid TargetId,
    string Title,
    DateTimeOffset? StartsAt,
    string? Location,
    int MaxUses,
    int Uses,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt,
    TeamRole Role = TeamRole.Player,
    int? StartsOffsetMinutes = null)
{
    /// <summary>Le début, avec le décalage du fuseau de l'organisateur quand il est connu (US-071).</summary>
    public DateTimeOffset? LocalStartsAt => StartsAt is { } start && StartsOffsetMinutes is { } minutes
        ? start.ToOffset(TimeSpan.FromMinutes(minutes))
        : StartsAt;
}

/// <summary>Une personne entrée par un lien.</summary>
public sealed record InvitationMemberRecord(Guid InvitationId, Guid UserId, string DisplayName, DateTimeOffset JoinedAt);

/// <summary>L'instantané publié par un organisateur pour une équipe (US-067), tel que la base le garde.</summary>
/// <param name="Content">Le JSON d'un <see cref="TeamSnapshot"/>.</param>
public sealed record SnapshotRecord(
    Guid OwnerId, InvitationTarget Target, Guid TargetId, string Content, DateTimeOffset PublishedAt);

/// <summary>La page publique d'un match (US-030), telle que la base la garde ; le jeton n'y est que sous forme d'empreinte.</summary>
/// <param name="Content">Le JSON d'un <see cref="PublicMatch"/>.</param>
public sealed record PublicMatchRecord(
    Guid OwnerId, Guid MatchId, string TokenHash, string Content, DateTimeOffset PublishedAt);

/// <summary>La réponse d'un invité à un match (US-027), telle que la base la garde.</summary>
public sealed record RsvpRecord(
    Guid OwnerId, Guid TargetId, Guid UserId, RsvpResponse Response, DateTimeOffset AnsweredAt);

/// <summary>Ce qu'un membre peut lire par un lien qu'il a utilisé.</summary>
/// <param name="Snapshot">L'instantané ; null si l'organisateur n'en a pas (ou plus) publié.</param>
public sealed record MemberView(InvitationRecord Invitation, SnapshotRecord? Snapshot);

/// <summary>Comment s'est passée une acceptation.</summary>
public enum AcceptOutcome
{
    /// <summary>La personne est entrée et une place est prise.</summary>
    Joined,

    /// <summary>La personne était déjà entrée : rien ne change, aucune place n'est reprise.</summary>
    AlreadyMember,

    /// <summary>Le lien n'existe pas.</summary>
    NotFound,

    Revoked,
    Expired,
    Full,

    /// <summary>C'est l'organisateur lui-même : il n'a pas à rejoindre son propre lien.</summary>
    Own,
}

/// <param name="Invitation">Le lien concerné ; null s'il n'existe pas.</param>
public sealed record AcceptResult(AcceptOutcome Outcome, InvitationRecord? Invitation, DateTimeOffset? JoinedAt);

/// <summary>Les liens d'invitation et leurs adhésions (US-026).</summary>
public interface IInvitationStore
{
    Task AddAsync(InvitationRecord invitation, CancellationToken cancellationToken);

    Task<InvitationRecord?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Les liens d'un organisateur pour une équipe ou un match, du plus récent au plus ancien.</summary>
    Task<IReadOnlyList<InvitationRecord>> ListAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken);

    /// <summary>Ceux qui sont entrés par les liens d'un organisateur pour cette équipe ou ce match.</summary>
    Task<IReadOnlyList<InvitationMemberRecord>> MembersAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken);

    /// <summary>Révoque le lien ; faux s'il n'existe pas ou n'est pas à cet organisateur. Sans effet s'il l'est déjà.</summary>
    Task<bool> RevokeAsync(Guid ownerId, Guid id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Fait entrer une personne. Tout se joue en une transaction qui verrouille le lien : deux personnes qui arrivent
    /// ensemble ne peuvent pas prendre la dernière place toutes les deux.
    /// </summary>
    Task<AcceptResult> AcceptAsync(
        string tokenHash, Guid userId, string displayName, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Les équipes et matchs qu'une personne a rejoints, du plus récent au plus ancien.</summary>
    Task<IReadOnlyList<(InvitationRecord Invitation, DateTimeOffset JoinedAt)>> JoinedAsync(
        Guid userId, CancellationToken cancellationToken);

    /// <summary>Publie, ou remplace, l'instantané d'une équipe ou d'un match de cet organisateur (US-067).</summary>
    Task SaveSnapshotAsync(SnapshotRecord snapshot, CancellationToken cancellationToken);

    /// <summary>L'instantané publié ; null s'il n'y en a pas.</summary>
    Task<SnapshotRecord?> GetSnapshotAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken);

    /// <summary>La page publique d'un match de cet organisateur ; null s'il n'y en a pas.</summary>
    Task<PublicMatchRecord?> GetPublicMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken);

    /// <summary>La page publique qui porte cette empreinte de jeton ; null si inconnue ou désactivée.</summary>
    Task<PublicMatchRecord?> FindPublicMatchByHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Crée ou remplace la page publique d'un match (US-030).</summary>
    Task SavePublicMatchAsync(PublicMatchRecord page, CancellationToken cancellationToken);

    /// <summary>Désactive la page publique ; faux s'il n'y en avait pas.</summary>
    Task<bool> DeletePublicMatchAsync(Guid ownerId, Guid matchId, CancellationToken cancellationToken);

    /// <summary>Les réponses des invités à un match de cet organisateur.</summary>
    Task<IReadOnlyList<RsvpRecord>> ListRsvpAsync(Guid ownerId, Guid targetId, CancellationToken cancellationToken);

    /// <summary>La réponse d'un invité ; null s'il n'a pas répondu.</summary>
    Task<RsvpRecord?> GetRsvpAsync(Guid ownerId, Guid targetId, Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Écrit la réponse seulement si l'invité n'avait pas répondu ou si sa réponse actuelle est l'une de
    /// <paramref name="allowedPrevious"/> (cas vide : il ne doit pas avoir répondu). Rend la réponse gardée, ou null si
    /// quelqu'un a répondu entre-temps. Un « Je viens » devient « en attente » quand les <paramref name="capacity"/>
    /// places sont prises (US-029) ; la place se compte et s'écrit sous un verrou, pour que deux arrivées en même temps
    /// ne prennent pas la dernière place toutes les deux. Les <paramref name="excluded"/> (joueurs déjà inscrits par
    /// l'organisateur, US-028) ne comptent pas dans les places prises. <paramref name="capacity"/> nul : pas de limite.
    /// </summary>
    Task<RsvpResponse?> SaveRsvpAsync(
        RsvpRecord record,
        IReadOnlyCollection<RsvpResponse> allowedPrevious,
        int? capacity,
        IReadOnlyCollection<Guid> excluded,
        CancellationToken cancellationToken);

    /// <summary>
    /// Fait passer de « en attente » à « Je viens » les premiers de la liste, dans la limite des places libres
    /// (<paramref name="capacity"/> moins les « Je viens »), et d'au plus <paramref name="max"/> personnes si ce nombre
    /// est donné. Les <paramref name="excluded"/> ne prennent pas de place : s'ils attendent, ils entrent aussitôt.
    /// Rend les personnes promues.
    /// </summary>
    Task<IReadOnlyList<Guid>> PromoteWaitingAsync(
        Guid ownerId, Guid targetId, int capacity, int? max, IReadOnlyCollection<Guid> excluded, CancellationToken cancellationToken);

    /// <summary>
    /// Retire les « peut-être » d'un match : leur réponse devient « retiré automatiquement ». Rend les joueurs retirés.
    /// </summary>
    Task<IReadOnlyList<Guid>> RemoveMaybesAsync(Guid ownerId, Guid targetId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Les rôles donnés aux membres d'une équipe ; un membre sans ligne est un joueur (US-069).</summary>
    Task<IReadOnlyDictionary<Guid, TeamRole>> ListRolesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken);

    /// <summary>Mes rôles dans les équipes que j'ai rejointes, par propriétaire et équipe (US-069).</summary>
    Task<IReadOnlyDictionary<(Guid OwnerId, Guid TeamId), TeamRole>> RolesOfAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>L'effectif partagé de l'équipe ; null tant qu'il n'est pas géré sur le serveur (US-070).</summary>
    Task<IReadOnlyList<RosterRow>?> ListRosterAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken);

    /// <summary>
    /// Prend l'effectif de la copie publiée et le gère sur le serveur ; sans effet s'il l'est déjà. Rend l'effectif
    /// courant. Sous verrou : deux éditeurs qui ouvrent ensemble ne le créent qu'une fois.
    /// </summary>
    Task<IReadOnlyList<RosterRow>> SeedRosterAsync(
        Guid ownerId, Guid teamId, IReadOnlyList<RosterRow> rows, CancellationToken cancellationToken);

    Task AddRosterAsync(RosterRow row, CancellationToken cancellationToken);

    /// <summary>Modifie la ligne si sa version est celle que l'auteur a lue.</summary>
    Task<RosterWrite> UpdateRosterAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, string name, string? positionCode,
        Guid actorId, string? actorName, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Retire la ligne si sa version est celle que l'auteur a lue.</summary>
    Task<RosterWrite> DeleteRosterAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, CancellationToken cancellationToken);

    /// <summary>Le propriétaire reprend l'effectif de son appareil : le serveur ne le gère plus. Faux s'il ne l'était pas.</summary>
    Task<bool> ReleaseRosterAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken);

    /// <summary>Le calendrier partagé de l'équipe ; null tant qu'il n'est pas géré sur le serveur (US-070, lot 3).</summary>
    Task<IReadOnlyList<FixtureRow>?> ListFixturesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken);

    /// <summary>Prend les matchs de la copie publiée et les gère sur le serveur ; sans effet s'ils le sont déjà. Sous verrou.</summary>
    Task<IReadOnlyList<FixtureRow>> SeedFixturesAsync(
        Guid ownerId, Guid teamId, IReadOnlyList<FixtureRow> rows, CancellationToken cancellationToken);

    Task AddFixtureAsync(FixtureRow row, CancellationToken cancellationToken);

    /// <summary>Modifie la ligne si sa version est celle que l'auteur a lue.</summary>
    Task<FixtureWrite> UpdateFixtureAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, DateTimeOffset startsAt, string? location,
        int playersPerSide, string? actorName, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Retire la ligne si sa version est celle que l'auteur a lue.</summary>
    Task<FixtureWrite> DeleteFixtureAsync(
        Guid ownerId, Guid teamId, Guid id, int expectedVersion, CancellationToken cancellationToken);

    /// <summary>Le propriétaire reprend le calendrier de son appareil. Faux s'il n'était pas géré ici.</summary>
    Task<bool> ReleaseFixturesAsync(Guid ownerId, Guid teamId, CancellationToken cancellationToken);

    /// <summary>Un lien de cet organisateur, par identifiant ; null s'il n'existe pas ou n'est pas à lui (US-070).</summary>
    Task<InvitationRecord?> GetAsync(Guid ownerId, Guid id, CancellationToken cancellationToken);

    /// <summary>Ajoute une ligne au journal (US-070) et retire les plus anciennes au-delà des limites.</summary>
    Task AddJournalAsync(JournalRecord entry, CancellationToken cancellationToken);

    /// <summary>Le journal d'une équipe ou d'un match, du plus récent au plus ancien.</summary>
    Task<IReadOnlyList<JournalEntry>> ListJournalAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken);

    /// <summary>Donne, ou remplace, le rôle d'un membre d'une équipe (US-069).</summary>
    Task SetRoleAsync(Guid ownerId, Guid teamId, Guid userId, TeamRole role, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Supprime les liens de cette équipe ou de ce match qui ont expiré ou ont été révoqués avant
    /// <paramref name="before"/> et que personne n'a utilisés (US-071). Un lien utilisé reste : les adhésions y tiennent.
    /// Rend le nombre de liens supprimés.
    /// </summary>
    Task<int> PurgeAsync(Guid ownerId, InvitationTarget target, Guid targetId, DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Retire l'instantané ; faux s'il n'y en avait pas.</summary>
    Task<bool> DeleteSnapshotAsync(
        Guid ownerId, InvitationTarget target, Guid targetId, CancellationToken cancellationToken);

    /// <summary>
    /// Ce que voit un membre : le lien qu'il a utilisé et l'instantané de l'organisateur. Null si cette personne n'est
    /// pas entrée par ce lien : rien ne distingue alors un lien inconnu d'un lien qui n'est pas le sien.
    /// </summary>
    Task<MemberView?> MemberViewAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken);

    /// <summary>
    /// Un membre se retire : sa ligne disparaît et sa place est rendue au lien. Faux s'il n'était pas membre.
    /// </summary>
    Task<bool> LeaveAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken);
}

/// <summary>Une ligne du journal, avec l'équipe ou le match auquel elle appartient (US-070).</summary>
public sealed record JournalRecord(
    Guid OwnerId,
    InvitationTarget Target,
    Guid TargetId,
    JournalEntry Entry);

/// <summary>Une ligne de l'effectif partagé (US-070, lot 2).</summary>
public sealed record RosterRow(
    Guid Id,
    Guid OwnerId,
    Guid TeamId,
    string Name,
    TeamRole Role,
    string? PositionCode,
    int Version,
    Guid UpdatedBy,
    string? UpdatedByName,
    DateTimeOffset UpdatedAt)
{
    public RosterMember ToMember() => new(Id, Name, Role, PositionCode, Version, UpdatedByName, UpdatedAt);
}

/// <summary>Le sort d'une écriture sur l'effectif : faite, refusée parce que la ligne a changé, ou ligne disparue.</summary>
public enum RosterWriteOutcome
{
    Done,
    Conflict,
    NotFound,
}

/// <summary>Le résultat d'une écriture ; <see cref="Row"/> est la ligne après l'écriture, ou la ligne courante en cas de conflit.</summary>
public sealed record RosterWrite(RosterWriteOutcome Outcome, RosterRow? Row);

/// <summary>Une ligne du calendrier partagé (US-070, lot 3).</summary>
public sealed record FixtureRow(
    Guid Id,
    Guid OwnerId,
    Guid TeamId,
    DateTimeOffset StartsAt,
    string? Location,
    int PlayersPerSide,
    int Version,
    Guid UpdatedBy,
    string? UpdatedByName,
    DateTimeOffset UpdatedAt)
{
    public TeamFixture ToFixture() => new(Id, StartsAt, Location, PlayersPerSide, Version, UpdatedByName, UpdatedAt);
}

/// <summary>Le sort d'une écriture sur le calendrier.</summary>
public sealed record FixtureWrite(RosterWriteOutcome Outcome, FixtureRow? Row);
