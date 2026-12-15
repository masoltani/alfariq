namespace AlFariq.Application.Auth;

/// <summary>
/// Le compte de l'utilisateur (US-021). Il est facultatif : sans compte, toute l'appli reste utilisable. La session
/// est gardée sur l'appareil et renouvelée en arrière-plan ; hors ligne, l'utilisateur reste connecté.
/// </summary>
public interface IAccountService
{
    /// <summary>Vrai si cette installation connaît Supabase Auth (adresse et clé publique renseignées).</summary>
    bool IsConfigured { get; }

    /// <summary>La session en cours, ou <c>null</c> si personne n'est connecté.</summary>
    AuthSession? Session { get; }

    bool IsSignedIn => Session is not null;

    /// <summary>Levé à chaque connexion, déconnexion ou renouvellement.</summary>
    event Action? Changed;

    /// <summary>Relit la session gardée sur l'appareil et la renouvelle si besoin ; une fois au démarrage.</summary>
    Task InitializeAsync();

    /// <summary>Crée le compte : un code de confirmation est envoyé par e-mail.</summary>
    Task<AuthResult> SignUpAsync(string email, string password);

    Task<AuthResult> ConfirmSignUpAsync(string email, string code);

    Task<AuthResult> SignInAsync(string email, string password);

    /// <summary>Envoie un code de connexion par e-mail (réussit même si l'adresse est inconnue).</summary>
    Task<AuthResult> RequestSignInCodeAsync(string email);

    Task<AuthResult> SignInWithCodeAsync(string email, string code);

    /// <summary>Envoie un code de réinitialisation par e-mail (réussit même si l'adresse est inconnue).</summary>
    Task<AuthResult> RequestPasswordResetAsync(string email);

    /// <summary>Vérifie le code, change le mot de passe et connecte l'utilisateur.</summary>
    Task<AuthResult> ResetPasswordAsync(string email, string code, string newPassword);

    /// <summary>
    /// Termine une confirmation d'e-mail ou une réinitialisation faite en touchant le lien reçu : ouvre la session
    /// contenue dans le lien.
    /// </summary>
    Task<AuthResult> SignInWithLinkAsync(AuthLink link);

    /// <summary>Change le mot de passe du compte connecté (après un lien « mot de passe oublié »).</summary>
    Task<AuthResult> ChangePasswordAsync(string newPassword);

    /// <summary>Renouvelle la session si elle expire bientôt ; hors ligne, la session est conservée.</summary>
    Task RefreshIfNeededAsync();

    /// <summary>Termine la session de cet appareil, même sans réseau ; les données locales restent.</summary>
    Task SignOutAsync();

    /// <summary>Un jeton d'accès valable (renouvelé au besoin), ou <c>null</c> si déconnecté ou expiré.</summary>
    Task<string?> GetAccessTokenAsync();
}
