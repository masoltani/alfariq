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
    DateTimeOffset? RevokedAt);

/// <summary>Une personne entrée par un lien.</summary>
public sealed record InvitationMemberRecord(Guid InvitationId, Guid UserId, string DisplayName, DateTimeOffset JoinedAt);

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
}
