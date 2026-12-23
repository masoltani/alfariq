using System.Globalization;
using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>
/// La page publique d'un match (US-030), rendue par l'API : les messageries lisent ses balises Open Graph, ce que ne
/// peut pas faire l'application statique. Elle montre date, lieu, équipes, composition et score ; jamais de donnée
/// privée. Tout ce qui vient d'un utilisateur est échappé, et aucun script n'y tourne.
/// </summary>
public static class PublicMatchHtml
{
    public static string Render(PublicMatch match, DateTimeOffset publishedAt, string pageLink, string appLink, string language)
    {
        ArgumentNullException.ThrowIfNull(match);

        var texts = TextsFor(language);
        var title = Title(match, texts);
        var description = string.Join(" · ", Details(match, texts));
        var direction = language == "ar" ? "rtl" : "ltr";
        var score = match.Status == MatchStatus.Finished && match.TeamA.Score is { } goalsA
            ? $"<p class=\"score\">{goalsA} – {match.TeamB?.Score ?? 0}</p>"
            : string.Empty;
        var teams = string.Concat(new[] { match.TeamA, match.TeamB }.OfType<PublicTeam>().Select(team => TeamHtml(team, texts)));

        return $$"""
            <!doctype html>
            <html lang="{{language}}" dir="{{direction}}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex, nofollow">
            <meta name="referrer" content="no-referrer">
            <title>{{Encode(title)}}</title>
            <meta property="og:type" content="website">
            <meta property="og:site_name" content="AlFariq">
            <meta property="og:title" content="{{Encode(title)}}">
            <meta property="og:description" content="{{Encode(description)}}">
            <meta property="og:url" content="{{Encode(pageLink)}}">
            <meta name="description" content="{{Encode(description)}}">
            <style>
            body{font-family:system-ui,sans-serif;margin:0;padding:1rem;line-height:1.5;max-width:40rem;margin-inline:auto}
            .score{font-size:2.5rem;font-weight:700;text-align:center;margin:.5rem 0}
            .teams{display:flex;flex-wrap:wrap;gap:1rem}.team{flex:1 1 14rem}
            .muted{color:#666}ul{padding-inline-start:1.2rem}
            </style>
            </head>
            <body>
            <h1>{{Encode(title)}}</h1>
            <p class="muted">{{Encode(description)}}</p>
            {{score}}
            <div class="teams">{{teams}}</div>
            <p class="muted">{{Encode(string.Format(CultureInfo.InvariantCulture, texts.Updated, InvitationPage.FormatStart(publishedAt)))}}</p>
            <p><a href="{{Encode(appLink)}}">{{Encode(texts.Open)}}</a></p>
            </body>
            </html>
            """;
    }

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
            </head>
            <body>
            <p>{Encode(texts.Unknown)}</p>
            <p><a href="{Encode(appLink)}">{Encode(texts.Open)}</a></p>
            </body>
            </html>
            """;
    }

    private static string Title(PublicMatch match, Texts texts)
    {
        var versus = match.TeamB is null ? match.TeamA.Name : $"{match.TeamA.Name} – {match.TeamB.Name}";
        return match.Status == MatchStatus.Finished && match.TeamA.Score is { } a
            ? match.TeamB is null ? $"{match.TeamA.Name} {a}" : $"{match.TeamA.Name} {a} – {match.TeamB.Score ?? 0} {match.TeamB.Name}"
            : match.Status == MatchStatus.Cancelled ? $"{versus} ({texts.Cancelled})" : versus;
    }

    private static List<string> Details(PublicMatch match, Texts texts)
    {
        var parts = new List<string> { InvitationPage.FormatStart(match.StartsAt) };
        if (!string.IsNullOrWhiteSpace(match.Location))
        {
            parts.Add(match.Location);
        }

        if (match.Status == MatchStatus.Cancelled)
        {
            parts.Add(texts.Cancelled);
        }

        return parts;
    }

    private static string TeamHtml(PublicTeam team, Texts texts)
    {
        var players = team.Players.Count == 0
            ? $"<p class=\"muted\">{Encode(texts.NoPlayers)}</p>"
            : "<ul>" + string.Concat(team.Players.Select(name => $"<li>{Encode(name)}</li>")) + "</ul>";
        return $"<section class=\"team\"><h2>{Encode(team.Name)}</h2>{players}</section>";
    }

    private static string Encode(string value) => value
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);

    private static Texts TextsFor(string language) => language switch
    {
        "ar" => new Texts("مُلغاة", "لا يوجد لاعبون", "آخر تحديث: {0}", "فتح التطبيق", "صفحة غير معروفة أو معطّلة"),
        "en" => new Texts("cancelled", "No players yet", "Last updated: {0}", "Open the app", "Unknown or disabled page"),
        _ => new Texts("annulé", "Pas encore de joueurs", "Dernière mise à jour : {0}", "Ouvrir l'application", "Page inconnue ou désactivée"),
    };

    private sealed record Texts(string Cancelled, string NoPlayers, string Updated, string Open, string Unknown);
}
