namespace AlFariq.Domain;

/// <summary>Une équipe sur la page publique d'un match : un nom, les noms des joueurs, un score (US-030).</summary>
public sealed record PublicTeam(string Name, IReadOnlyList<string> Players, int? Score);

/// <summary>
/// Ce que la page publique d'un match montre (US-030) : date, lieu, équipes, composition, score. Rien de privé n'y
/// entre : ni e-mail, ni note, ni commentaire, ni identifiant de compte.
/// </summary>
/// <param name="TeamB">L'adversaire ; null pour un match d'une seule équipe.</param>
public sealed record PublicMatch(
    DateTimeOffset StartsAt,
    int DurationMinutes,
    string SportCode,
    int PlayersPerSide,
    string? Location,
    MatchStatus Status,
    PublicTeam TeamA,
    PublicTeam? TeamB);

/// <summary>Le résultat d'une publication.</summary>
/// <param name="Link">Le lien complet ; seulement quand il vient d'être créé (le serveur n'en garde que l'empreinte).</param>
public sealed record PublicMatchPublished(string? Link, DateTimeOffset PublishedAt);

/// <summary>Où en est la page publique d'un match, pour son organisateur.</summary>
public sealed record PublicMatchStatus(bool Active, DateTimeOffset? PublishedAt);

public static class PublicMatchRules
{
    public const int MaxPlayersPerTeam = Match.MaxPlayersPerSide * 2;
    public const int MaxJsonLength = 16_000;

    public static string? Validate(PublicMatch? page)
    {
        if (page is null || page.TeamA is null)
        {
            return "Page vide.";
        }

        if (SportCatalog.Find(page.SportCode) is null)
        {
            return "Sport inconnu.";
        }

        if (page.PlayersPerSide is < Match.MinPlayersPerSide or > Match.MaxPlayersPerSide
            || page.DurationMinutes is < Match.MinDurationMinutes or > Match.MaxDurationMinutes
            || !Enum.IsDefined(page.Status))
        {
            return "Match hors limites.";
        }

        if (page.Location is { } location && location.Trim().Length > Match.MaxLocationLength)
        {
            return "Lieu trop long.";
        }

        foreach (var team in new[] { page.TeamA, page.TeamB }.OfType<PublicTeam>())
        {
            if (team.Name is null || team.Name.Trim().Length is 0 or > Team.MaxNameLength
                || team.Players is null || team.Players.Count > MaxPlayersPerTeam
                || team.Players.Any(name => string.IsNullOrWhiteSpace(name) || name.Trim().Length > Player.MaxNameLength)
                || team.Score is < 0 or > MatchSide.MaxScore)
            {
                return "Équipe invalide.";
            }
        }

        return null;
    }

    public static PublicMatch Clean(PublicMatch page) => page with
    {
        Location = string.IsNullOrWhiteSpace(page.Location) ? null : page.Location.Trim(),
        TeamA = CleanTeam(page.TeamA),
        TeamB = page.TeamB is null ? null : CleanTeam(page.TeamB),
    };

    private static PublicTeam CleanTeam(PublicTeam team) =>
        team with { Name = team.Name.Trim(), Players = team.Players.Select(name => name.Trim()).ToList() };
}
