using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>Compose ce qu'une équipe montre à ses membres (US-067).</summary>
public static class TeamSnapshotBuilder
{
    /// <summary>
    /// L'instantané d'une équipe : nom, format, effectif avec rôle et poste principal, matchs à venir. Rien de privé n'y
    /// entre : ni niveau, ni note, ni identifiant du répertoire (RG-JOU-06).
    /// </summary>
    public static TeamSnapshot Build(TeamDetail detail, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(detail);

        // Un poste d'un autre sport (le joueur est aussi gardien de futsal) n'a pas de sens pour cette équipe.
        var sport = SportCatalog.Find(detail.Team.SportCode);
        var members = detail.Members
            .Select(player => new SharedMember(
                Shorten(player.Name, Player.MaxNameLength),
                detail.Roles.GetValueOrDefault(player.Id, TeamRole.Player),
                player.GetRatedPositions().Select(position => position.Code)
                    .FirstOrDefault(code => sport?.HasPosition(code) == true)))
            .ToList();

        var matches = detail.Matches
            .Where(match => match.Status == MatchStatus.Planned && !match.IsOver(now))
            .OrderBy(match => match.StartsAt)
            .Take(SharedTeamRules.MaxMatches)
            .Select(match => new SharedMatch(
                match.StartsAt,
                string.IsNullOrWhiteSpace(match.Location) ? null : Shorten(match.Location, Match.MaxLocationLength),
                match.PlayersPerSide))
            .ToList();

        return new TeamSnapshot(
            Shorten(detail.Team.Name, Team.MaxNameLength),
            detail.Team.SportCode,
            detail.Team.ColorCode,
            detail.Team.PlayersPerSide,
            members.Take(SharedTeamRules.MaxMembers).ToList(),
            matches);
    }

    /// <summary>
    /// La copie d'un match pour ses invités (US-068) : date, lieu, format, statut et noms des joueurs inscrits. Rien de
    /// privé n'y entre.
    /// </summary>
    public static MatchSnapshot Build(MatchLineup lineup)
    {
        ArgumentNullException.ThrowIfNull(lineup);

        var match = lineup.Match;
        var names = lineup.TeamA.Players
            .Concat(lineup.TeamB.Players)
            .Concat(lineup.Unassigned)
            .Select(player => Shorten(player.Name, Player.MaxNameLength))
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .Take(SharedMatchRules.MaxPlayers)
            .ToList();
        return new MatchSnapshot(
            match.StartsAt,
            match.DurationMinutes,
            match.SportCode,
            match.PlayersPerSide,
            match.IsSingleTeam,
            string.IsNullOrWhiteSpace(match.Location) ? null : Shorten(match.Location, Match.MaxLocationLength),
            match.Status,
            names,
            match.MaybeHoursBefore,
            match.MaybeAction,
            match.ShowAnswers,
            match.AutoPromote,
            lineup.TeamA.Players.Concat(lineup.TeamB.Players).Concat(lineup.Unassigned)
                .Where(player => player.AccountId is not null)
                .Select(player => player.AccountId!.Value)
                .Distinct()
                .Take(SharedMatchRules.MaxPlayers)
                .ToList());
    }

    /// <summary>
    /// La page publique d'un match (US-030) : équipes, composition, score. Le nom d'une équipe vient du match ou, à
    /// défaut, « Équipe A » / « Équipe B » ; rien de privé n'y entre.
    /// </summary>
    public static PublicMatch BuildPublic(MatchSheet sheet, string teamAFallback, string teamBFallback)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        var lineup = sheet.Lineup;

        var match = lineup.Match;
        PublicTeam Team(TeamLineup team, string fallback, int? score) => new(
            Shorten(string.IsNullOrWhiteSpace(team.Name) ? fallback : team.Name, Domain.Team.MaxNameLength),
            team.Starters.Concat(team.Others).Select(player => Shorten(player.Name, Player.MaxNameLength))
                .Take(PublicMatchRules.MaxPlayersPerTeam).ToList(),
            score);

        return new PublicMatch(
            match.StartsAt,
            match.DurationMinutes,
            match.SportCode,
            match.PlayersPerSide,
            string.IsNullOrWhiteSpace(match.Location) ? null : Shorten(match.Location, Match.MaxLocationLength),
            match.Status,
            Team(lineup.TeamA, teamAFallback, sheet.Score?.A),
            match.IsSingleTeam ? null : Team(lineup.TeamB, teamBFallback, sheet.Score?.B));
    }

    private static string Shorten(string text, int max)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
