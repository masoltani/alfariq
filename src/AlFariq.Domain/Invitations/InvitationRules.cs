using System.Security.Cryptography;
using System.Text;

namespace AlFariq.Domain;

/// <summary>Les règles des liens d'invitation (US-026, RG-INV-01 à RG-INV-04).</summary>
public static class InvitationRules
{
    public const int MinValidityDays = 1;
    public const int MaxValidityDays = 30;

    /// <summary>RG-INV-01 : sept jours par défaut.</summary>
    public const int DefaultValidityDays = 7;

    public const int MinUses = 1;
    public const int MaxUses = 200;
    public const int MaxTitleLength = 80;
    public const int MaxLocationLength = 100;
    public const int MaxDisplayNameLength = 40;

    /// <summary>Le jeton est de 32 octets aléatoires en base 64 sans remplissage : 43 caractères.</summary>
    public const int TokenLength = 43;

    /// <summary>Un nouveau jeton : 256 bits aléatoires, impossible à deviner.</summary>
    public static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// L'empreinte gardée par le serveur à la place du jeton : une fuite de la base ne donne aucun lien utilisable.
    /// </summary>
    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    /// <summary>Vrai si le texte a la forme d'un jeton ; évite d'interroger la base pour n'importe quoi.</summary>
    public static bool LooksLikeToken(string? token) =>
        token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>L'état d'un lien à un instant donné. La révocation l'emporte, puis l'expiration, puis les places.</summary>
    public static InvitationStatus StatusOf(
        DateTimeOffset now, DateTimeOffset expiresAt, DateTimeOffset? revokedAt, int uses, int maxUses)
    {
        if (revokedAt is not null)
        {
            return InvitationStatus.Revoked;
        }

        if (now >= expiresAt)
        {
            return InvitationStatus.Expired;
        }

        return uses >= maxUses ? InvitationStatus.Full : InvitationStatus.Active;
    }

    /// <summary>Le premier défaut de la demande, ou null si elle est valable.</summary>
    public static string? Validate(CreateInvitationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!Enum.IsDefined(request.Target))
        {
            return "Cible inconnue.";
        }

        if (request.TargetId == Guid.Empty)
        {
            return "Identifiant de la cible manquant.";
        }

        var title = request.Title?.Trim() ?? "";
        if (title.Length is 0 or > MaxTitleLength)
        {
            return $"Le titre doit contenir de 1 à {MaxTitleLength} caractères.";
        }

        if (request.Location is { } location && location.Trim().Length > MaxLocationLength)
        {
            return $"Le lieu ne peut pas dépasser {MaxLocationLength} caractères.";
        }

        if (request.Target == InvitationTarget.Team && request.StartsAt is not null)
        {
            return "Une équipe n'a pas de date.";
        }

        if (!Enum.IsDefined(request.Role)
            || request.Role != TeamRole.Player
                && (request.Target != InvitationTarget.Team || !ServerTeamRules.IsAssignable(request.Role)))
        {
            return "Rôle invalide pour ce lien.";
        }

        if (request.MaxUses is < MinUses or > MaxUses)
        {
            return $"Le nombre de places va de {MinUses} à {MaxUses}.";
        }

        return request.ValidityDays is < MinValidityDays or > MaxValidityDays
            ? $"La durée va de {MinValidityDays} à {MaxValidityDays} jours."
            : null;
    }

    /// <summary>Le nombre de jours pendant lesquels un lien expiré ou révoqué que personne n'a utilisé reste visible (US-071).</summary>
    public const int PurgeAfterDays = 7;

    /// <summary>Le nom montré à l'organisateur : nettoyé et borné, jamais vide.</summary>
    public static string CleanDisplayName(string? name)
    {
        var cleaned = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > MaxDisplayNameLength)
        {
            cleaned = cleaned[..MaxDisplayNameLength].TrimEnd();
        }

        return cleaned.Length == 0 ? "?" : cleaned;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
