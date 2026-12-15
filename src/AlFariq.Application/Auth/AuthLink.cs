namespace AlFariq.Application.Auth;

/// <summary>
/// Ce que Supabase met à la fin de l'adresse quand on touche le lien d'un e-mail (confirmation d'inscription,
/// mot de passe oublié...) : la session dans le fragment (<c>#access_token=...</c>), ou une erreur.
/// </summary>
public sealed record AuthLink(
    string? Type,
    string? AccessToken,
    string? RefreshToken,
    long? ExpiresIn,
    string? ErrorCode,
    string? ErrorDescription)
{
    public bool IsError => !string.IsNullOrEmpty(ErrorCode);

    public bool HasSession => !string.IsNullOrEmpty(AccessToken) && !string.IsNullOrEmpty(RefreshToken);

    /// <summary>Lien « mot de passe oublié » : la page doit demander un nouveau mot de passe.</summary>
    public bool IsRecovery => string.Equals(Type, "recovery", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Lit le fragment d'une adresse. Rend <c>null</c> si elle n'en contient aucun des champs attendus (page ouverte
    /// sans lien).
    /// </summary>
    public static AuthLink? Parse(string? uri)
    {
        var hash = uri?.IndexOf('#') ?? -1;
        if (uri is null || hash < 0)
        {
            return null;
        }

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in uri[(hash + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            fields[Decode(pair[..separator])] = Decode(pair[(separator + 1)..]);
        }

        if (!fields.ContainsKey("access_token") && !fields.ContainsKey("error") && !fields.ContainsKey("error_code"))
        {
            return null;
        }

        return new AuthLink(
            fields.GetValueOrDefault("type"),
            fields.GetValueOrDefault("access_token"),
            fields.GetValueOrDefault("refresh_token"),
            long.TryParse(fields.GetValueOrDefault("expires_in"), out var seconds) ? seconds : null,
            fields.GetValueOrDefault("error_code") ?? fields.GetValueOrDefault("error"),
            fields.GetValueOrDefault("error_description"));
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
