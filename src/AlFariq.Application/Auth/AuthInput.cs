using System.Text.RegularExpressions;

namespace AlFariq.Application.Auth;

/// <summary>Contrôles de saisie du compte, faits avant tout appel réseau.</summary>
public static partial class AuthInput
{
    public const int MinPasswordLength = 8;
    public const int MinCodeLength = 6;
    public const int MaxCodeLength = 10;

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    /// <summary>Adresse sans espaces autour et en minuscules (Supabase ne distingue pas la casse).</summary>
    public static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsValidEmail(string? email)
    {
        var normalized = NormalizeEmail(email);
        return normalized.Length <= 254 && EmailPattern().IsMatch(normalized);
    }

    public static bool IsValidPassword(string? password) => (password?.Length ?? 0) >= MinPasswordLength;

    /// <summary>
    /// Code à chiffres (6 à 10) ; les espaces collés ou ajoutés par le clavier sont ignorés.
    /// </summary>
    public static bool TryNormalizeCode(string? input, out string code)
    {
        code = new string((input ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).ToArray());
        return code.Length is >= MinCodeLength and <= MaxCodeLength && code.All(char.IsAsciiDigit);
    }
}
