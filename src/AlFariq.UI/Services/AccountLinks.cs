using System.Text.RegularExpressions;

namespace AlFariq.UI.Services;

/// <summary>Les adresses de retour que la page du compte accepte (US-026).</summary>
public static partial class AccountLinks
{
    /// <summary>
    /// Vrai pour « invitation/{jeton} » seulement : une adresse de retour venue d'un lien ne doit jamais mener
    /// ailleurs que dans l'appli (pas de redirection ouverte).
    /// </summary>
    public static bool IsInvitationPath(string? path) => path is not null && InvitationPath().IsMatch(path);

    [GeneratedRegex("^invitation/[A-Za-z0-9_-]{43}\\z")]
    private static partial Regex InvitationPath();
}
