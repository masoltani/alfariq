using AlFariq.Domain;

namespace AlFariq.Application.Invitations;

/// <summary>Pourquoi une action sur les invitations n'a pas abouti (US-026).</summary>
public enum InvitationProblem
{
    /// <summary>Cette installation n'a pas d'API : les invitations ne sont pas disponibles.</summary>
    Unavailable,

    /// <summary>Le serveur n'a pas pu être joint : les invitations exigent le réseau.</summary>
    Offline,

    /// <summary>Personne n'est connecté, ou la session n'est plus valable.</summary>
    Unauthorized,

    /// <summary>Le lien n'existe pas (ou plus).</summary>
    NotFound,

    Revoked,
    Expired,
    Full,

    /// <summary>C'est son propre lien.</summary>
    Own,

    /// <summary>L'organisateur n'a pas (ou plus) publié l'équipe (US-067).</summary>
    NotPublished,

    /// <summary>La réponse est définitive : il faut une nouvelle invitation de l'organisateur (US-027).</summary>
    Locked,

    /// <summary>Le match n'accepte plus de réponses : terminé, annulé, commencé ou délai passé (US-027).</summary>
    Closed,

    /// <summary>Trop de liens actifs, ou trop de demandes en peu de temps.</summary>
    TooMany,

    /// <summary>Le serveur a refusé la demande.</summary>
    Invalid,

    /// <summary>Mon rôle dans l'équipe ne permet pas cette action (US-069).</summary>
    Forbidden,

    /// <summary>Quelqu'un d'autre a modifié cette ligne depuis ma lecture ; rien n'a été écrit (US-070).</summary>
    Conflict,

    /// <summary>Il faut se reconnecter avant cette action sensible : la dernière connexion est trop ancienne (US-032).</summary>
    ReauthRequired,

    Server,
}

/// <summary>
/// L'effectif partagé que je modifie (US-070) : celui de mon équipe (propriétaire) ou celui de l'équipe que j'ai
/// rejointe (par mon adhésion).
/// </summary>
public readonly record struct RosterTarget(Guid Id, bool IsOwner)
{
    public static RosterTarget OfTeam(Guid teamId) => new(teamId, true);

    public static RosterTarget OfMembership(Guid invitationId) => new(invitationId, false);

    /// <summary>Le chemin de l'API, sans barre finale.</summary>
    public string Path => IsOwner ? $"invitations/team/{Id}/roster" : $"invitations/joined/{Id}/roster";

    /// <summary>Le chemin du calendrier partagé, sans barre finale.</summary>
    public string FixturesPath => IsOwner ? $"invitations/team/{Id}/fixtures" : $"invitations/joined/{Id}/fixtures";
}

/// <summary>Le résultat d'un appel : la valeur, ou le problème.</summary>
public sealed record InvitationResult<T>(T? Value, InvitationProblem? Problem)
{
    public bool Succeeded => Problem is null;

    public static InvitationResult<T> Success(T value) => new(value, null);

    public static InvitationResult<T> Failure(InvitationProblem problem) => new(default, problem);
}

/// <summary>
/// Les invitations par lien (US-026). Elles passent toutes par le serveur, donc par le réseau : le client n'en garde
/// aucune copie locale, et rien n'est mis en attente.
/// </summary>
public interface IInvitationService
{
    /// <summary>Vrai si cette installation a une API et un compte : sinon les invitations sont masquées.</summary>
    bool IsAvailable { get; }

    /// <summary>Vrai si quelqu'un est connecté.</summary>
    bool IsSignedIn { get; }

    Task<InvitationResult<CreatedInvitation>> CreateAsync(
        CreateInvitationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Le journal d'une de mes équipes ou d'un de mes matchs partagés (US-070).</summary>
    Task<InvitationResult<JournalList>> GetJournalAsync(
        InvitationTarget target, Guid targetId, CancellationToken cancellationToken = default);

    /// <summary>Le journal de l'équipe ou du match que j'ai rejoint, sans ce qui ne regarde que le propriétaire (US-070).</summary>
    Task<InvitationResult<JournalList>> GetJoinedJournalAsync(
        Guid invitationId, CancellationToken cancellationToken = default);

    /// <summary>L'effectif partagé ; la première lecture d'un éditeur le fait gérer par le serveur (US-070).</summary>
    /// <param name="peek">Regarder sans faire gérer l'effectif par le serveur (US-070, lot 4).</param>
    Task<InvitationResult<RosterView>> GetRosterAsync(
        RosterTarget target, CancellationToken cancellationToken = default, bool peek = false);

    Task<InvitationResult<RosterMember>> AddRosterMemberAsync(
        RosterTarget target, RosterEditRequest request, CancellationToken cancellationToken = default);

    /// <summary>Modifie un joueur dont j'ai lu la version ; <see cref="InvitationProblem.Conflict"/> si elle a changé.</summary>
    Task<InvitationResult<RosterMember>> UpdateRosterMemberAsync(
        RosterTarget target, Guid memberId, RosterEditRequest request, CancellationToken cancellationToken = default);

    Task<InvitationResult<bool>> RemoveRosterMemberAsync(
        RosterTarget target, Guid memberId, int expectedVersion, CancellationToken cancellationToken = default);

    /// <summary>Je reprends l'effectif de mon appareil : republier le remplace de nouveau (propriétaire).</summary>
    Task<InvitationResult<bool>> ReleaseRosterAsync(Guid teamId, CancellationToken cancellationToken = default);

    /// <summary>Le calendrier partagé ; la première lecture d'un éditeur le fait gérer par le serveur (US-070, lot 3).</summary>
    /// <param name="peek">Regarder sans faire gérer le calendrier par le serveur.</param>
    Task<InvitationResult<FixtureView>> GetFixturesAsync(
        RosterTarget target, CancellationToken cancellationToken = default, bool peek = false);

    Task<InvitationResult<TeamFixture>> AddFixtureAsync(
        RosterTarget target, FixtureEditRequest request, CancellationToken cancellationToken = default);

    /// <summary>Modifie un match dont j'ai lu la version ; <see cref="InvitationProblem.Conflict"/> si elle a changé.</summary>
    Task<InvitationResult<TeamFixture>> UpdateFixtureAsync(
        RosterTarget target, Guid fixtureId, FixtureEditRequest request, CancellationToken cancellationToken = default);

    Task<InvitationResult<bool>> RemoveFixtureAsync(
        RosterTarget target, Guid fixtureId, int expectedVersion, CancellationToken cancellationToken = default);

    /// <summary>Je reprends le calendrier de mon appareil (propriétaire).</summary>
    Task<InvitationResult<bool>> ReleaseFixturesAsync(Guid teamId, CancellationToken cancellationToken = default);

    Task<InvitationResult<InvitationList>> ListAsync(
        InvitationTarget target, Guid targetId, CancellationToken cancellationToken = default);

    Task<InvitationResult<bool>> RevokeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>L'aperçu d'un lien ; sans compte.</summary>
    Task<InvitationResult<InvitationPreview>> PreviewAsync(string token, CancellationToken cancellationToken = default);

    Task<InvitationResult<AcceptedInvitation>> AcceptAsync(
        string token, string displayName, CancellationToken cancellationToken = default);

    Task<InvitationResult<JoinedList>> JoinedAsync(CancellationToken cancellationToken = default);

    /// <summary>Publie l'instantané de l'équipe pour ceux qui l'ont rejointe (US-067), ou le remplace.</summary>
    Task<InvitationResult<SnapshotPublished>> PublishTeamAsync(
        Guid teamId, TeamSnapshot snapshot, CancellationToken cancellationToken = default);

    /// <summary>Arrête de partager l'équipe : les membres ne la voient plus.</summary>
    Task<InvitationResult<bool>> StopSharingTeamAsync(Guid teamId, CancellationToken cancellationToken = default);

    /// <summary>L'équipe que j'ai rejointe, telle que l'organisateur l'a publiée.</summary>
    Task<InvitationResult<SharedTeam>> GetSharedTeamAsync(
        Guid invitationId, CancellationToken cancellationToken = default);

    /// <summary>Publie la copie du match pour ses invités (US-068), ou la remplace.</summary>
    Task<InvitationResult<SnapshotPublished>> PublishMatchAsync(
        Guid matchId, MatchSnapshot snapshot, CancellationToken cancellationToken = default);

    /// <summary>Arrête de partager le match : les invités ne le voient plus.</summary>
    Task<InvitationResult<bool>> StopSharingMatchAsync(Guid matchId, CancellationToken cancellationToken = default);

    /// <summary>Ce que le serveur garde du compte, en JSON lisible (US-032).</summary>
    Task<InvitationResult<string>> ExportAccountAsync(CancellationToken cancellationToken = default);

    /// <summary>Supprime le compte et ses données du serveur (US-032) ; exige une connexion récente.</summary>
    Task<InvitationResult<AccountDeleted>> DeleteAccountAsync(CancellationToken cancellationToken = default);

    /// <summary>Publie ou met à jour la page publique d'un match (US-030) ; <paramref name="renew"/> change le lien.</summary>
    Task<InvitationResult<PublicMatchPublished>> PublishPublicMatchAsync(
        Guid matchId, PublicMatch page, bool renew = false, CancellationToken cancellationToken = default);

    /// <summary>Où en est la page publique d'un match.</summary>
    Task<InvitationResult<PublicMatchStatus>> GetPublicMatchStatusAsync(
        Guid matchId, CancellationToken cancellationToken = default);

    /// <summary>Désactive la page publique : le lien cesse de marcher.</summary>
    Task<InvitationResult<bool>> StopPublicMatchAsync(Guid matchId, CancellationToken cancellationToken = default);

    /// <summary>Le match auquel j'ai été invité, tel que l'organisateur l'a publié.</summary>
    Task<InvitationResult<SharedMatchView>> GetSharedMatchAsync(
        Guid invitationId, CancellationToken cancellationToken = default);

    /// <summary>Je réponds à l'invitation à un match (US-027) ; rend les réponses à jour.</summary>
    Task<InvitationResult<MatchRsvp>> RespondAsync(
        Guid invitationId, RsvpAnswer answer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je fais passer en « Je viens » le premier de la liste d'attente de mon match, s'il reste une place (US-029) ;
    /// rend le nombre de personnes promues.
    /// </summary>
    Task<InvitationResult<int>> PromoteNextAsync(Guid matchId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je donne un rôle à l'un des membres de mon équipe (US-069) ; seul le propriétaire le peut, et le président ne
    /// s'attribue pas.
    /// </summary>
    Task<InvitationResult<bool>> SetMemberRoleAsync(
        Guid teamId, Guid memberId, TeamRole role, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je crée un lien d'invitation pour l'équipe que j'ai rejointe (US-069) ; refusé si mon rôle ne permet pas d'inviter.
    /// </summary>
    Task<InvitationResult<CreatedInvitation>> CreateMemberLinkAsync(
        Guid invitationId, int maxUses, int validityDays, CancellationToken cancellationToken = default);

    /// <summary>Mes notifications (US-031), les plus récentes d'abord.</summary>
    Task<InvitationResult<NotificationList>> ListNotificationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Le nombre de mes notifications non lues (US-031), pour le badge.</summary>
    Task<InvitationResult<int>> UnreadNotificationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Marque des notifications comme lues (US-031) ; sans identifiant, toutes. Rend la liste à jour.</summary>
    Task<InvitationResult<NotificationList>> MarkNotificationsReadAsync(
        IReadOnlyList<Guid>? ids, CancellationToken cancellationToken = default);

    /// <summary>Je me retire de l'équipe ou du match que j'ai rejoint ; la place est rendue au lien.</summary>
    Task<InvitationResult<bool>> LeaveAsync(Guid invitationId, CancellationToken cancellationToken = default);
}
