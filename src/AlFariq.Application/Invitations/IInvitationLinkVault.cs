namespace AlFariq.Application.Invitations;

/// <summary>
/// Garde, sur l'appareil qui l'a créé, le lien d'invitation complet (US-071). Le serveur n'en garde que l'empreinte :
/// sans cette copie locale, le lien ne se montre qu'une fois. La copie n'est jamais synchronisée ; elle appartient au
/// compte connecté et n'est lue par aucun autre.
/// </summary>
public interface IInvitationLinkVault
{
    /// <summary>Garde le lien d'une invitation. Sans effet quand personne n'est connecté.</summary>
    Task SaveAsync(Guid invitationId, string link, CancellationToken cancellationToken = default);

    /// <summary>Le lien gardé pour cette invitation, ou null (autre appareil, lien oublié, personne de connecté).</summary>
    Task<string?> GetAsync(Guid invitationId, CancellationToken cancellationToken = default);

    /// <summary>Oublie le lien (révocation).</summary>
    Task ForgetAsync(Guid invitationId, CancellationToken cancellationToken = default);
}
