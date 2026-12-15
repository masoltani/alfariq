namespace AlFariq.Application.Auth;

/// <summary>La session d'un utilisateur connecté (US-021) : jetons Supabase et identité.</summary>
/// <param name="AccessToken">Jeton court (JWT) envoyé à l'API.</param>
/// <param name="RefreshToken">Jeton qui sert à obtenir le prochain jeton d'accès, sans action de l'utilisateur.</param>
/// <param name="ExpiresAt">Fin de validité du jeton d'accès.</param>
/// <param name="UserId">Identifiant de l'utilisateur dans Supabase Auth.</param>
/// <param name="Email">Adresse e-mail du compte.</param>
public sealed record AuthSession(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    string UserId,
    string Email);
