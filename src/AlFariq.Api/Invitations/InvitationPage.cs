using System.Globalization;
using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>
/// La page d'aperçu d'un lien (US-026). L'appli est une application statique : les messageries ne peuvent pas lire son
/// contenu. Ce lien-ci pointe donc vers l'API, qui répond une page minimale avec les balises Open Graph (titre, date,
/// lieu), puis envoie la personne vers l'appli. Tout ce qui vient d'un utilisateur est échappé.
/// </summary>
public static class InvitationPage
{
    /// <summary>La langue de la page : arabe, anglais ou français (par défaut), d'après <c>Accept-Language</c>.</summary>
    public static string LanguageOf(string? acceptLanguage)
    {
        var first = (acceptLanguage ?? "").Split(',', ';')[0].Trim().ToLowerInvariant();
        return first.StartsWith("ar", StringComparison.Ordinal) ? "ar"
            : first.StartsWith("en", StringComparison.Ordinal) ? "en"
            : "fr";
    }

    /// <summary>La page ; <paramref name="appLink"/> est l'adresse de l'appli où mène la personne.</summary>
    public static string Render(InvitationPreview preview, string appLink, string pageLink, string language)
    {
        ArgumentNullException.ThrowIfNull(preview);

        var texts = TextsFor(language);
        var heading = Encode(string.Format(
            CultureInfo.InvariantCulture,
            preview.Target == InvitationTarget.Team ? texts.TeamTitle : texts.MatchTitle,
            preview.Title));
        var description = Encode(Describe(preview, texts));
        var direction = language == "ar" ? "rtl" : "ltr";

        return $"""
            <!doctype html>
            <html lang="{language}" dir="{direction}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex, nofollow">
            <meta name="referrer" content="no-referrer">
            <title>{heading}</title>
            <meta property="og:type" content="website">
            <meta property="og:site_name" content="AlFariq">
            <meta property="og:title" content="{heading}">
            <meta property="og:description" content="{description}">
            <meta property="og:url" content="{Encode(pageLink)}">
            <meta name="description" content="{description}">
            <meta http-equiv="refresh" content="0;url={Encode(appLink)}">
            </head>
            <body>
            <h1>{heading}</h1>
            <p>{description}</p>
            <p><a href="{Encode(appLink)}">{Encode(texts.Open)}</a></p>
            </body>
            </html>
            """;
    }

    /// <summary>La page d'un lien inconnu : rien n'est révélé, et la personne est quand même envoyée vers l'appli.</summary>
    public static string RenderUnknown(string appLink, string language)
    {
        var texts = TextsFor(language);
        var direction = language == "ar" ? "rtl" : "ltr";
        return $"""
            <!doctype html>
            <html lang="{language}" dir="{direction}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex, nofollow">
            <meta name="referrer" content="no-referrer">
            <title>{Encode(texts.Unknown)}</title>
            <meta http-equiv="refresh" content="0;url={Encode(appLink)}">
            </head>
            <body>
            <p>{Encode(texts.Unknown)}</p>
            <p><a href="{Encode(appLink)}">{Encode(texts.Open)}</a></p>
            </body>
            </html>
            """;
    }

    /// <summary>« 2026-12-24 20:00 UTC+01:00 », ou « … UTC » quand le décalage est nul.</summary>
    public static string FormatStart(DateTimeOffset start)
    {
        var offset = start.Offset;
        var label = offset == TimeSpan.Zero
            ? "UTC"
            : string.Create(CultureInfo.InvariantCulture, $"UTC{(offset < TimeSpan.Zero ? '-' : '+')}{offset.Duration():hh\\:mm}");
        return $"{start.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} {label}";
    }

    private static string Describe(InvitationPreview preview, Texts texts)
    {
        var parts = new List<string>();
        if (preview.Status != InvitationStatus.Active)
        {
            parts.Add(preview.Status switch
            {
                InvitationStatus.Revoked => texts.Revoked,
                InvitationStatus.Expired => texts.Expired,
                _ => texts.Full,
            });
        }

        if (preview.StartsAt is { } start)
        {
            // US-071 : l'heure de l'organisateur, avec son décalage (« UTC+01:00 »), et non l'heure UTC.
            parts.Add(FormatStart(start));
        }

        if (!string.IsNullOrWhiteSpace(preview.Location))
        {
            parts.Add(preview.Location);
        }

        if (preview.Status == InvitationStatus.Active)
        {
            parts.Add(string.Format(CultureInfo.InvariantCulture, texts.Places, preview.PlacesLeft));
        }

        return string.Join(" · ", parts);
    }

    // Seuls les cinq caractères qui ouvrent ou ferment du HTML sont remplacés : la page est en UTF-8, et l'arabe ou les
    // accents restent lisibles dans le code source que lisent les messageries.
    private static string Encode(string value) => value
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);

    private static Texts TextsFor(string language) => language switch
    {
        "ar" => new Texts(
            "دعوة للانضمام إلى فريق {0}", "دعوة إلى مباراة: {0}", "فتح التطبيق", "{0} مكان متبقٍّ",
            "ألغى المنظّم هذا الرابط", "انتهت صلاحية هذا الرابط", "لا توجد أماكن متبقية", "رابط غير معروف"),
        "en" => new Texts(
            "Invitation to join {0}", "Invitation to a match: {0}", "Open the app", "{0} places left",
            "The organizer revoked this link", "This link has expired", "No places left", "Unknown link"),
        _ => new Texts(
            "Invitation à rejoindre {0}", "Invitation à un match : {0}", "Ouvrir l'appli", "{0} places restantes",
            "L'organisateur a révoqué ce lien", "Ce lien a expiré", "Plus de places", "Lien inconnu"),
    };

    private sealed record Texts(
        string TeamTitle,
        string MatchTitle,
        string Open,
        string Places,
        string Revoked,
        string Expired,
        string Full,
        string Unknown);
}
