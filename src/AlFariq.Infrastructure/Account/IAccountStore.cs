using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Infrastructure;

/// <summary>Un lien d'invitation créé par le compte.</summary>
public sealed record ExportedInvitation(
    Guid Id, string Target, Guid TargetId, string Title, DateTimeOffset? StartsAt, string? Location, int MaxUses,
    int Uses, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt, DateTimeOffset? RevokedAt, string Role);

/// <summary>Une équipe ou un match rejoint par le compte.</summary>
public sealed record ExportedMembership(
    Guid InvitationId, string Target, Guid TargetId, string Title, string DisplayName, DateTimeOffset JoinedAt);

public sealed record ExportedAnswer(Guid TargetId, string Response, DateTimeOffset AnsweredAt);

public sealed record ExportedNotification(
    string Type, string Target, Guid TargetId, string Title, string? Actor, string? Response, DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

/// <summary>La copie qu'une équipe ou un match a publiée pour ses invités.</summary>
public sealed record ExportedShare(string Target, Guid TargetId, JsonElement Content, DateTimeOffset PublishedAt);

public sealed record ExportedPublicPage(Guid MatchId, JsonElement Content, DateTimeOffset PublishedAt);

/// <summary>Un rôle tenu par le compte dans l'équipe d'un autre.</summary>
public sealed record ExportedRole(Guid TeamId, string Role, DateTimeOffset UpdatedAt);

/// <summary>Une ligne du journal dont le compte est l'auteur.</summary>
public sealed record ExportedJournalLine(string Target, Guid TargetId, string Kind, string? Value, DateTimeOffset At);

/// <summary>Une donnée synchronisée du compte (profil, joueurs, matchs...).</summary>
public sealed record ExportedRecord(string Store, Guid Id, JsonElement Payload, DateTimeOffset UpdatedAt, bool Deleted);

/// <summary>Tout ce que le serveur garde du compte (US-032).</summary>
public sealed record AccountExport(
    Guid AccountId,
    DateTimeOffset ExportedAt,
    IReadOnlyList<ExportedInvitation> Invitations,
    IReadOnlyList<ExportedMembership> Memberships,
    IReadOnlyList<ExportedAnswer> Answers,
    IReadOnlyList<ExportedNotification> Notifications,
    IReadOnlyList<ExportedShare> SharedCopies,
    IReadOnlyList<ExportedPublicPage> PublicPages,
    IReadOnlyList<ExportedRole> Roles,
    IReadOnlyList<ExportedJournalLine> Journal,
    IReadOnlyList<ExportedRecord> SyncedData);

/// <summary>Lit et supprime ce que le serveur garde d'un compte (US-032).</summary>
public interface IAccountStore
{
    Task<AccountExport> ExportAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Supprime les données du compte, en une seule transaction : les équipes partagées passent à un organisateur
    /// s'il y en a un, sinon leur partage s'arrête ; les matchs partagés s'arrêtent ; le compte quitte les équipes et
    /// matchs des autres. Rejouable : sans rien à supprimer, rend zéro partout.
    /// </summary>
    Task<AccountDeleted> DeleteAsync(Guid userId, CancellationToken cancellationToken);
}
