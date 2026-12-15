using AlFariq.Application.Auth;

namespace AlFariq.Client.Core.Auth;

/// <summary>Garde la session sur l'appareil pour qu'elle survive à la fermeture de l'appli.</summary>
public interface ISessionStore
{
    /// <summary>La session gardée, ou <c>null</c> s'il n'y en a pas ou si elle est illisible.</summary>
    Task<AuthSession?> LoadAsync();

    /// <summary>Garde la session. N'échoue jamais : stockage bloqué, la session ne vit qu'en mémoire.</summary>
    Task SaveAsync(AuthSession session);

    Task ClearAsync();
}
