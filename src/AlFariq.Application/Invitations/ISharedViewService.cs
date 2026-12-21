using AlFariq.Domain;

namespace AlFariq.Application.Invitations;

/// <summary>Le résultat d'une lecture : la valeur, d'où elle vient, ou le problème.</summary>
/// <param name="FromCache">Vrai si le serveur n'a pas répondu et que la valeur est la dernière reçue (hors ligne).</param>
public sealed record SharedResult<T>(T? Value, InvitationProblem? Problem, bool FromCache)
{
    public bool Succeeded => Problem is null;

    public static SharedResult<T> Success(T value, bool fromCache = false) => new(value, null, fromCache);

    public static SharedResult<T> Failure(InvitationProblem problem) => new(default, problem, false);
}

/// <summary>
/// Ce que je vois des équipes que j'ai rejointes (US-067). Chaque lecture réussie est gardée sur l'appareil : sans
/// réseau, le dernier instantané reçu reste consultable.
/// </summary>
public interface ISharedViewService
{
    /// <summary>Mes adhésions ; la dernière liste reçue si le serveur ne répond pas.</summary>
    Task<SharedResult<JoinedList>> JoinedAsync(CancellationToken cancellationToken = default);

    /// <summary>L'équipe que j'ai rejointe ; le dernier instantané reçu si le serveur ne répond pas.</summary>
    Task<SharedResult<SharedTeam>> TeamAsync(Guid invitationId, CancellationToken cancellationToken = default);

    /// <summary>Le match auquel j'ai été invité ; la dernière copie reçue si le serveur ne répond pas.</summary>
    Task<SharedResult<SharedMatchView>> MatchAsync(Guid invitationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je réponds à l'invitation à un match (US-027). Il faut le réseau : la réponse ne se met pas en attente, car
    /// l'organisateur compte dessus. La copie gardée sur l'appareil est mise à jour.
    /// </summary>
    Task<InvitationResult<MatchRsvp>> RespondAsync(
        Guid invitationId, RsvpAnswer answer, CancellationToken cancellationToken = default);

    /// <summary>Je me retire ; ce qui était gardé sur l'appareil pour cette adhésion est effacé.</summary>
    Task<InvitationResult<bool>> LeaveAsync(Guid invitationId, CancellationToken cancellationToken = default);
}
