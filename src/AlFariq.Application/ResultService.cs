using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>Les événements d'un joueur dans un match : buts, passes, buts contre son camp, cartons.</summary>
public sealed record PlayerTally(
    Guid PlayerId, int Goals = 0, int Assists = 0, int OwnGoals = 0, int YellowCards = 0, int RedCards = 0)
{
    /// <summary>Vrai sans but ni passe : seuls ceux-là se saisissent avec le résultat.</summary>
    public bool IsEmpty => Goals == 0 && Assists == 0;
}

/// <summary>Un événement à enregistrer (US-019).</summary>
/// <param name="Type">Sa nature.</param>
/// <param name="PlayerId">Le joueur (le sortant pour un remplacement), qui doit jouer dans une des équipes.</param>
/// <param name="Minute">La minute, si elle est connue (de 1 à <see cref="MatchEvents.MaxMinute"/>).</param>
/// <param name="ReplacementId">Le joueur entrant, pour un remplacement seulement.</param>
public sealed record EventInput(
    MatchEventType Type, Guid PlayerId, int? Minute = null, Guid? ReplacementId = null);

/// <summary>Un résultat saisi.</summary>
/// <param name="ScoreA">Score de l'équipe A.</param>
/// <param name="ScoreB">Score de l'équipe B.</param>
/// <param name="Players">Les buteurs et les passeurs, facultatifs ; un joueur des équipes absent n'en a aucun.</param>
public sealed record ResultInput(int ScoreA, int ScoreB, IReadOnlyList<PlayerTally>? Players = null);

/// <summary>Un match, sa composition et son résultat.</summary>
/// <param name="Lineup">La composition.</param>
/// <param name="Score">Le score ; null tant que le match n'est pas terminé.</param>
/// <param name="Players">Les joueurs d'une équipe qui ont un événement, par identifiant.</param>
/// <param name="Events">Les événements des joueurs des équipes, du plus tôt au plus tard (US-019).</param>
public sealed record MatchSheet(
    MatchLineup Lineup,
    MatchScore? Score,
    IReadOnlyDictionary<Guid, PlayerTally> Players,
    IReadOnlyList<MatchEvent>? Events = null)
{
    public Match Match => Lineup.Match;

    /// <summary>Les événements, du plus tôt au plus tard.</summary>
    public IReadOnlyList<MatchEvent> EventList => Events ?? [];

    /// <summary>Le total des buts attribués aux joueurs d'une équipe, sans les buts contre son camp.</summary>
    public int PlayerGoals(TeamSide side) =>
        Lineup.Team(side).Players.Sum(player => Players.TryGetValue(player.Id, out var tally) ? tally.Goals : 0);

    /// <summary>Les buts contre leur camp marqués par l'équipe adverse : ils comptent pour cette équipe.</summary>
    public int OwnGoalsFor(TeamSide side) =>
        Lineup.Team(side == TeamSide.A ? TeamSide.B : TeamSide.A).Players
            .Sum(player => Players.TryGetValue(player.Id, out var tally) ? tally.OwnGoals : 0);

    /// <summary>Les buts à comparer au score : ceux de ses joueurs et les buts contre son camp adverses.</summary>
    public int GoalsCredited(TeamSide side) => PlayerGoals(side) + OwnGoalsFor(side);
}

/// <summary>
/// Résultat d'un match (US-012) : le score de chaque équipe et, si on le souhaite, les buteurs et les passeurs.
/// Valider un score rend le match « Terminé » (RG-RES-05) ; il reste modifiable (RG-MAT-05).
/// </summary>
public sealed class ResultService
{
    private static readonly HashSet<MatchEventType> ValidEventTypes = new()
    {
        MatchEventType.Goal,
        MatchEventType.Assist,
        MatchEventType.OwnGoal,
        MatchEventType.YellowCard,
        MatchEventType.RedCard,
        MatchEventType.Substitution
    };

    private readonly IRepository<Match> _matches;
    private readonly IRepository<MatchSide> _sides;
    private readonly IRepository<MatchEvent> _events;
    private readonly LineupService _lineups;

    // Un résultat s'écrit en plusieurs documents : un seul enregistrement à la fois.
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public ResultService(
        IRepository<Match> matches,
        IRepository<MatchSide> sides,
        IRepository<MatchEvent> events,
        LineupService lineups)
    {
        _matches = matches;
        _sides = sides;
        _events = events;
        _lineups = lineups;
    }

    /// <summary>La feuille d'un match ; null si le match est introuvable.</summary>
    public async Task<MatchSheet?> GetAsync(Guid matchId, CancellationToken cancellationToken = default)
    {
        var lineup = await _lineups.GetAsync(matchId, cancellationToken);
        if (lineup is null)
        {
            return null;
        }

        // Les événements d'un joueur retiré des équipes ne comptent plus. Ils se saisissent aussi avant la validation
        // du score : on les lit quel que soit le statut du match.
        var onTeam = TeamPlayers(lineup);
        var events = MatchEvents.Chronological(
            (await EventsAsync(matchId, cancellationToken)).Where(item => onTeam.Contains(item.PlayerId)
                && (item.ReplacementPlayerId is not { } entering || onTeam.Contains(entering))));
        var tallies = events
            .GroupBy(item => item.PlayerId)
            .ToDictionary(
                group => group.Key,
                group => new PlayerTally(
                    group.Key,
                    group.Count(item => item.Type == MatchEventType.Goal),
                    group.Count(item => item.Type == MatchEventType.Assist),
                    group.Count(item => item.Type == MatchEventType.OwnGoal),
                    group.Count(item => item.Type == MatchEventType.YellowCard),
                    group.Count(item => item.Type == MatchEventType.RedCard)));

        if (lineup.Match.Status != MatchStatus.Finished)
        {
            return new MatchSheet(lineup, null, tallies, events);
        }

        var sides = (await _sides.ListAsync(cancellationToken: cancellationToken))
            .Where(side => side.MatchId == matchId)
            .ToList();
        int ScoreOf(TeamSide side) => sides.FirstOrDefault(candidate => candidate.Side == side)?.Score ?? 0;

        return new MatchSheet(lineup, new MatchScore(ScoreOf(TeamSide.A), ScoreOf(TeamSide.B)), tallies, events);
    }

    /// <summary>
    /// Ajoute un événement (but, passe, but contre son camp, carton) à un match, avec sa minute si on la connaît.
    /// Le statut du match ne change pas.
    /// </summary>
    /// <exception cref="ArgumentException">Sport sans événements, ou type inconnu.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Minute hors de 1 à la durée plus le temps additionnel.</exception>
    /// <exception cref="KeyNotFoundException">Le match est introuvable.</exception>
    /// <exception cref="InvalidOperationException">Match annulé, ou joueur sans équipe dans ce match.</exception>
    public async Task<MatchEvent> AddEventAsync(
        Guid matchId, EventInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            await RequireValidEventAsync(matchId, input, cancellationToken);
            return await _events.AddAsync(
                new MatchEvent
                {
                    MatchId = matchId,
                    PlayerId = input.PlayerId,
                    Type = input.Type,
                    Minute = input.Minute,
                    ReplacementPlayerId = ReplacementOf(input),
                },
                cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Modifie le type, le joueur ou la minute d'un événement.</summary>
    /// <exception cref="KeyNotFoundException">L'événement est introuvable.</exception>
    /// <exception cref="ArgumentException">Voir <see cref="AddEventAsync"/>.</exception>
    /// <exception cref="InvalidOperationException">Voir <see cref="AddEventAsync"/>.</exception>
    public async Task UpdateEventAsync(
        Guid eventId, EventInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var item = await _events.GetAsync(eventId, cancellationToken: cancellationToken)
                ?? throw new KeyNotFoundException($"Aucun événement actif avec l'identifiant {eventId}.");
            await RequireValidEventAsync(item.MatchId, input, cancellationToken);

            item.Type = input.Type;
            item.PlayerId = input.PlayerId;
            item.Minute = input.Minute;
            item.ReplacementPlayerId = ReplacementOf(input);
            await _events.UpdateAsync(item, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Supprime un événement ; sans effet s'il n'existe plus.</summary>
    public async Task DeleteEventAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            if (await _events.GetAsync(eventId, cancellationToken: cancellationToken) is not null)
            {
                await _events.DeleteAsync(eventId, cancellationToken);
            }
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task RequireValidEventAsync(Guid matchId, EventInput input, CancellationToken cancellationToken)
    {
        // Use cached HashSet for faster validation than Enum.IsDefined
        if (!ValidEventTypes.Contains(input.Type))
        {
            throw new ArgumentException("Type d'événement inconnu.", nameof(input));
        }

        var lineup = await _lineups.GetAsync(matchId, cancellationToken)
            ?? throw new KeyNotFoundException($"Aucun match actif avec l'identifiant {matchId}.");
        if (lineup.Match.Status == MatchStatus.Cancelled)
        {
            throw new InvalidOperationException("Un match annulé n'a pas d'événements.");
        }

        if (!SportCatalog.CountsGoals(lineup.Match.SportCode))
        {
            throw new ArgumentException("Ce sport n'a pas d'événements.", nameof(input));
        }

        if (!MatchEvents.IsValidMinute(lineup.Match, input.Minute))
        {
            throw new ArgumentOutOfRangeException(
                nameof(input), input.Minute, $"De 1 à {MatchEvents.MaxMinute(lineup.Match)}.");
        }

        // Check if player is in either team without creating a HashSet
        var playerIsInTeam = lineup.TeamA.Players.Any(p => p.Id == input.PlayerId)
            || lineup.TeamB.Players.Any(p => p.Id == input.PlayerId);
        if (!playerIsInTeam)
        {
            throw new InvalidOperationException("Le joueur d'un événement doit jouer dans une des équipes.");
        }

        if (input.Type != MatchEventType.Substitution)
        {
            if (input.ReplacementId is not null)
            {
                throw new ArgumentException("Seul un remplacement a un joueur entrant.", nameof(input));
            }

            return;
        }

        if (input.ReplacementId is not { } entering || entering == input.PlayerId)
        {
            throw new ArgumentException("Un remplacement désigne un sortant et un entrant différents.", nameof(input));
        }

        var team = lineup.TeamA.Players.Any(player => player.Id == input.PlayerId) ? lineup.TeamA : lineup.TeamB;
        if (team.Players.All(player => player.Id != entering))
        {
            throw new InvalidOperationException("Le sortant et l'entrant doivent être de la même équipe.");
        }

        // Une fois les joueurs placés sur le terrain, le sortant est un joueur placé et l'entrant un remplaçant.
        // Sans placement, tous les joueurs de l'équipe sont admis. La composition ne change pas.
        if (team.OnPitch.Count > 0
            && (team.OnPitch.Values.All(player => player.Id != input.PlayerId)
                || team.OffPitch.All(player => player.Id != entering)))
        {
            throw new InvalidOperationException("Le sortant doit être sur le terrain et l'entrant remplaçant.");
        }
    }

    private static Guid? ReplacementOf(EventInput input) =>
        input.Type == MatchEventType.Substitution ? input.ReplacementId : null;

    /// <summary>Enregistre ou corrige un résultat ; le match devient « Terminé ».</summary>
    /// <exception cref="ArgumentException">
    /// Score ou nombre hors limites, joueur cité deux fois, ou buteurs pour un sport sans buts.
    /// </exception>
    /// <exception cref="KeyNotFoundException">Le match est introuvable.</exception>
    /// <exception cref="InvalidOperationException">
    /// Le match est annulé, ou un buteur ou un passeur ne joue dans aucune équipe ; rien n'est alors enregistré.
    /// </exception>
    public async Task SaveAsync(Guid matchId, ResultInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        RequireCount(input.ScoreA);
        RequireCount(input.ScoreB);
        var wanted = (input.Players ?? []).ToDictionary(tally => tally.PlayerId);
        foreach (var tally in wanted.Values)
        {
            RequireCount(tally.Goals);
            RequireCount(tally.Assists);
        }

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var lineup = await _lineups.GetAsync(matchId, cancellationToken)
                ?? throw new KeyNotFoundException($"Aucun match actif avec l'identifiant {matchId}.");
            if (lineup.Match.Status == MatchStatus.Cancelled)
            {
                throw new InvalidOperationException("Un match annulé n'a pas de résultat.");
            }

            var onTeam = TeamPlayers(lineup);
            var cited = wanted.Values.Where(tally => !tally.IsEmpty).ToList();
            if (cited.Count > 0 && !SportCatalog.CountsGoals(lineup.Match.SportCode))
            {
                throw new ArgumentException("Ce sport ne compte pas de buteurs.", nameof(input));
            }

            if (cited.Any(tally => !onTeam.Contains(tally.PlayerId)))
            {
                throw new InvalidOperationException("Un buteur ou un passeur doit jouer dans une des équipes.");
            }

            foreach (var player in await EventsByPlayerAsync(matchId, onTeam, cancellationToken))
            {
                var tally = wanted.GetValueOrDefault(player.PlayerId) ?? new PlayerTally(player.PlayerId);
                await ResizeAsync(matchId, player, MatchEventType.Goal, tally.Goals, cancellationToken);
                await ResizeAsync(matchId, player, MatchEventType.Assist, tally.Assists, cancellationToken);
            }

            await _lineups.SetScoresAsync(matchId, input.ScoreA, input.ScoreB, cancellationToken);

            // Le statut change en dernier : un match n'est jamais « Terminé » sans son score. Le match est réécrit à
            // chaque correction, ce qui date la dernière modification (RG-MAT-05).
            lineup.Match.Status = MatchStatus.Finished;
            await _matches.UpdateAsync(lineup.Match, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Efface un résultat saisi par erreur : le match redevient « Planifié ».</summary>
    /// <exception cref="KeyNotFoundException">Le match est introuvable.</exception>
    /// <exception cref="InvalidOperationException">Le match n'est pas terminé.</exception>
    public async Task ClearAsync(Guid matchId, CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var match = await _matches.GetAsync(matchId, cancellationToken: cancellationToken)
                ?? throw new KeyNotFoundException($"Aucun match actif avec l'identifiant {matchId}.");
            if (match.Status != MatchStatus.Finished)
            {
                throw new InvalidOperationException("Ce match n'a pas de résultat.");
            }

            match.Status = MatchStatus.Planned;
            match.Clock = MatchClock.Empty;
            await _matches.UpdateAsync(match, cancellationToken);
            await _lineups.SetScoresAsync(matchId, null, null, cancellationToken);

            foreach (var item in await EventsAsync(matchId, cancellationToken))
            {
                await _events.DeleteAsync(item.Id, cancellationToken);
            }
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private static HashSet<Guid> TeamPlayers(MatchLineup lineup) =>
        lineup.TeamA.Players.Concat(lineup.TeamB.Players).Select(player => player.Id).ToHashSet();

    private static void RequireCount(int value)
    {
        if (value is < 0 or > MatchSide.MaxScore)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"De 0 à {MatchSide.MaxScore}.");
        }
    }

    private async Task<List<MatchEvent>> EventsAsync(Guid matchId, CancellationToken cancellationToken) =>
        (await _events.ListAsync(cancellationToken: cancellationToken))
            .Where(item => item.MatchId == matchId)
            .ToList();

    /// <summary>Les événements enregistrés de chaque joueur des équipes.</summary>
    private async Task<List<PlayerEvents>> EventsByPlayerAsync(
        Guid matchId, HashSet<Guid> players, CancellationToken cancellationToken)
    {
        var events = await EventsAsync(matchId, cancellationToken);
        return players
            .Select(id => new PlayerEvents(id, events.Where(item => item.PlayerId == id).ToList()))
            .ToList();
    }

    /// <summary>Ajoute ou supprime des événements d'un type jusqu'au nombre voulu.</summary>
    private async Task ResizeAsync(
        Guid matchId, PlayerEvents player, MatchEventType type, int count, CancellationToken cancellationToken)
    {
        var existing = player.Events.Where(item => item.Type == type).ToList();
        foreach (var extra in existing.Skip(count))
        {
            await _events.DeleteAsync(extra.Id, cancellationToken);
        }

        for (var i = existing.Count; i < count; i++)
        {
            await _events.AddAsync(
                new MatchEvent { MatchId = matchId, PlayerId = player.PlayerId, Type = type }, cancellationToken);
        }
    }

    private sealed record PlayerEvents(Guid PlayerId, IReadOnlyList<MatchEvent> Events);
}
