namespace AlFariq.Application.Auth;

/// <summary>Pourquoi une opération de compte a échoué.</summary>
public enum AuthError
{
    /// <summary>Les comptes ne sont pas configurés dans cette installation.</summary>
    NotConfigured,

    InvalidCredentials,
    EmailNotConfirmed,

    /// <summary>Code faux, déjà utilisé ou expiré.</summary>
    InvalidCode,

    WeakPassword,
    InvalidEmail,
    AccountExists,

    /// <summary>Aucun compte pour cette adresse (jamais montré tel quel : voir <c>AccountService</c>).</summary>
    UnknownAccount,

    RateLimited,

    /// <summary>Pas de réseau, ou le serveur ne répond pas.</summary>
    Offline,

    /// <summary>Le jeton de renouvellement n'est plus accepté : il faut se reconnecter.</summary>
    SessionExpired,

    Unknown,
}

/// <summary>Résultat d'une opération de compte : réussie, code envoyé par e-mail, ou échec.</summary>
public sealed record AuthResult(AuthError? Error = null, bool CodeSent = false)
{
    public bool Succeeded => Error is null;

    /// <summary>Réussi : l'utilisateur est connecté.</summary>
    public static AuthResult SignedIn { get; } = new();

    /// <summary>Réussi : un code a été envoyé par e-mail, il reste à le saisir.</summary>
    public static AuthResult Sent { get; } = new(CodeSent: true);

    public static AuthResult Failed(AuthError error) => new(error);
}
