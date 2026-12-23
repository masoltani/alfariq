using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Ce à quoi une invitation donne accès (US-026).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InvitationTarget>))]
public enum InvitationTarget
{
    Team,
    Match,
}

/// <summary>L'état d'un lien d'invitation, calculé à partir de ses dates et de son compteur.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InvitationStatus>))]
public enum InvitationStatus
{
    /// <summary>Le lien fonctionne encore.</summary>
    Active,

    /// <summary>La date d'expiration est passée.</summary>
    Expired,

    /// <summary>L'organisateur a révoqué le lien.</summary>
    Revoked,

    /// <summary>Toutes les places ont été prises.</summary>
    Full,
}

/// <summary>
/// Crée un lien d'invitation. Le serveur ne connaît ni les équipes ni les matchs de l'appareil (ils restent privés) :
/// c'est l'organisateur qui donne ce que l'aperçu doit montrer.
/// </summary>
/// <param name="Target">Équipe ou match.</param>
/// <param name="TargetId">L'identifiant local de l'équipe ou du match.</param>
/// <param name="Title">Le nom de l'équipe, ou le titre du match, montré dans l'aperçu.</param>
/// <param name="StartsAt">La date du match ; null pour une équipe.</param>
/// <param name="Location">Le lieu du match ; null s'il n'est pas connu.</param>
/// <param name="MaxUses">Le nombre de places : le lien ne peut pas servir davantage.</param>
/// <param name="ValidityDays">La durée du lien, en jours.</param>
/// <param name="Role">
/// Le rôle que prend la personne qui entre par ce lien (US-071), pour une équipe : joueur, organisateur ou entraîneur.
/// Le serveur ne le donne jamais à quelqu'un qui a déjà mieux.
/// </param>
public sealed record CreateInvitationRequest(
    InvitationTarget Target,
    Guid TargetId,
    string Title,
    DateTimeOffset? StartsAt,
    string? Location,
    int MaxUses,
    int ValidityDays,
    TeamRole Role = TeamRole.Player);

/// <summary>Un lien d'invitation, tel que l'organisateur le suit. Le jeton n'y figure jamais.</summary>
public sealed record InvitationInfo(
    Guid Id,
    InvitationTarget Target,
    Guid TargetId,
    string Title,
    DateTimeOffset? StartsAt,
    string? Location,
    int MaxUses,
    int Uses,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    InvitationStatus Status,
    TeamRole Role = TeamRole.Player);

/// <summary>Le lien créé : le jeton n'est rendu qu'une fois, le serveur n'en garde que l'empreinte.</summary>
/// <param name="Link">L'adresse à partager (page d'aperçu lisible par les messageries).</param>
public sealed record CreatedInvitation(InvitationInfo Invitation, string Link);

/// <summary>Une personne entrée grâce à un lien.</summary>
/// <param name="Response">Sa réponse au match (US-027) ; null pour une équipe ou s'il n'a pas répondu.</param>
/// <param name="Role">Son rôle dans l'équipe (US-069), tel que le serveur le garde ; null pour un match.</param>
/// <param name="AccountId">
/// Le compte de cette personne (US-028), que l'organisateur peut relier à un joueur de son répertoire. Il ne le voit que
/// pour les gens entrés par ses propres liens.
/// </param>
/// <param name="WaitingRank">Son rang dans la liste d'attente (US-029), à partir de 1 ; null s'il n'y est pas.</param>
public sealed record InvitationMember(
    Guid InvitationId, string DisplayName, DateTimeOffset JoinedAt, RsvpResponse? Response = null, int? WaitingRank = null, Guid? AccountId = null, TeamRole? Role = null);

/// <summary>Les liens d'une équipe ou d'un match, et ceux qui les ont utilisés.</summary>
/// <param name="SharedAt">Quand l'équipe a été publiée pour ses membres (US-067) ; null si elle ne l'est pas.</param>
public sealed record InvitationList(
    IReadOnlyList<InvitationInfo> Invitations,
    IReadOnlyList<InvitationMember> Members,
    DateTimeOffset? SharedAt = null);

/// <summary>Ce que voit une personne qui ouvre un lien, connectée ou non.</summary>
public sealed record InvitationPreview(
    InvitationTarget Target,
    string Title,
    DateTimeOffset? StartsAt,
    string? Location,
    int PlacesLeft,
    DateTimeOffset ExpiresAt,
    InvitationStatus Status);

/// <summary>Ouvre ou accepte un lien : le jeton voyage dans le corps de la requête, jamais dans son adresse d'API.</summary>
public sealed record InvitationTokenRequest(string Token);

/// <summary>Accepte un lien. Le nom est celui que l'organisateur verra.</summary>
public sealed record AcceptInvitationRequest(string Token, string DisplayName);

/// <summary>Une équipe ou un match que j'ai rejoint par un lien.</summary>
/// <param name="Role">Mon rôle dans l'équipe (« Player ») ; null pour un match.</param>
public sealed record JoinedInvitation(
    Guid InvitationId,
    InvitationTarget Target,
    Guid TargetId,
    string Title,
    DateTimeOffset? StartsAt,
    string? Location,
    TeamRole? Role,
    DateTimeOffset JoinedAt);

/// <summary>Le rôle que le propriétaire de l'équipe donne à un membre (US-069).</summary>
public sealed record SetRoleRequest(TeamRole Role);

/// <summary>Un nouveau lien d'invitation créé par un membre autorisé, pour l'équipe qu'il a rejointe (US-069).</summary>
public sealed record CreateMemberLinkRequest(int MaxUses, int ValidityDays);

/// <summary>
/// Les droits d'un membre, côté serveur (US-069). Ce sont ceux de l'US-025 (<see cref="TeamAccess"/>), avec une
/// différence : le propriétaire de l'équipe, qui publie depuis son appareil, en est toujours le président.
/// </summary>
public static class ServerTeamRules
{
    /// <summary>Les rôles que le propriétaire peut donner : celui de président se transmet, il ne s'attribue pas.</summary>
    public static bool IsAssignable(TeamRole role) => role is TeamRole.Player or TeamRole.Organizer or TeamRole.Coach;

    /// <summary>Peut modifier l'effectif partagé (US-070) : président, entraîneur ou organisateur.</summary>
    public static bool CanEditRoster(TeamRole role) => RosterRules.CanEdit(role);

    /// <summary>Ce que peut faire un membre de cette équipe.</summary>
    public static TeamAccess AccessOf(TeamRole role) => new(HasPresident: true, role);
}

/// <summary>Les adhésions d'un compte.</summary>
public sealed record JoinedList(IReadOnlyList<JoinedInvitation> Items);

/// <summary>Le résultat d'une acceptation.</summary>
/// <param name="AlreadyMember">Vrai si la personne était déjà entrée : aucune place n'est prise.</param>
public sealed record AcceptedInvitation(JoinedInvitation Joined, bool AlreadyMember);
