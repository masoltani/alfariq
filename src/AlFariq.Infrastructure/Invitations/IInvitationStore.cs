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
