using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>Classement des formations d'une équipe d'un match selon les notes de poste (US-066).</summary>
public static class FormationRanker
{
    /// <summary>
    /// Évalue chaque formation du format du match avec les joueurs de l'équipe, placés ou non sur le terrain.
    /// Calculé à chaque appel : il suit donc la composition et les notes.
    /// </summary>
    public static FormationRanking Rank(MatchLineup lineup, TeamSide side)
    {
        ArgumentNullException.ThrowIfNull(lineup);

        var team = lineup.Team(side);
        var sport = SportCatalog.Find(lineup.Match.SportCode);
        var formations = FormationCatalog.For(lineup.Match.SportCode, lineup.Match.PlayersPerSide);
        var candidates = team.Players
            .Select(player => new SlotCandidate(
                player.Id,
                team.Positions.GetValueOrDefault(player.Id),
                WasOnPitch: false,
                LineupService.RatingsFor(player, sport, team.Positions.GetValueOrDefault(player.Id))))
            .ToList();

        return FormationAdvisor.Rank(formations, candidates);
    }
}
