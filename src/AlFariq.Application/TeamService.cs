using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>Saisie d'une équipe. Le nom est obligatoire.</summary>
public sealed record TeamInput(string Name, string SportCode, string ColorCode, int PlayersPerSide);

/// <summary>La fiche d'une équipe.</summary>
/// <param name="Team">L'équipe.</param>
/// <param name="Members">Son effectif (joueurs non supprimés), trié par nom.</param>
/// <param name="Matches">Ses matchs non supprimés, du plus récent au plus ancien.</param>
public sealed record TeamDetail(Team Team, IReadOnlyList<Player> Members, IReadOnlyList<Match> Matches);

/// <summary>
/// Mes équipes et leur effectif (US-034). Un joueur peut être dans plusieurs équipes ; retirer un joueur de
/// l'effectif ne le supprime ni du répertoire ni des matchs passés.
/// </summary>
public sealed class TeamService
{
    private readonly IRepository<Team> _teams;
    private readonly IRepository<TeamMember> _members;
    private readonly IRepository<Player> _players;
    private readonly IRepository<Match> _matches;
    private readonly PlayerService _directory;
    private readonly LineupService _lineups;

    // Lire puis écrire : une demande à la fois, pour qu'une seule équipe soit principale et qu'aucun joueur ne soit
    // inscrit deux fois à l'effectif.
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public TeamService(
        IRepository<Team> teams,
        IRepository<TeamMember> members,
        IRepository<Player> players,
        IRepository<Match> matches,
        PlayerService directory,
        LineupService lineups)
    {
        _teams = teams;
        _members = members;
        _players = players;
        _matches = matches;
        _directory = directory;
        _lineups = lineups;
    }

    /// <summary>Les équipes non supprimées, archivées comprises : la principale d'abord, puis par nom.</summary>
    public async Task<IReadOnlyList<Team>> ListAsync(CancellationToken cancellationToken = default) =>
        (await _teams.ListAsync(cancellationToken: cancellationToken))
            .OrderByDescending(team => team.IsMain)
            .ThenBy(team => team.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(team => team.Id)
            .ToList();

    /// <summary>Les équipes à proposer à la création d'un match : non archivées.</summary>
    public async Task<IReadOnlyList<Team>> ListSelectableAsync(CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken)).Where(team => !team.IsArchived).ToList();

    public Task<Team?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        _teams.GetAsync(id, cancellationToken: cancellationToken);

    /// <summary>Le nombre de joueurs de l'effectif de chaque équipe.</summary>
    public async Task<IReadOnlyDictionary<Guid, int>> CountMembersAsync(CancellationToken cancellationToken = default)
    {
        var players = (await _players.ListAsync(cancellationToken: cancellationToken)).Select(p => p.Id).ToHashSet();
        return (await _members.ListAsync(cancellationToken: cancellationToken))
            .Where(member => players.Contains(member.PlayerId))
            .Select(member => (member.TeamId, member.PlayerId))
            .Distinct()
            .GroupBy(member => member.TeamId)
            .ToDictionary(group => group.Key, group => group.Count());
    }

    /// <summary>La fiche d'une équipe ; null si elle est introuvable.</summary>
    public async Task<TeamDetail?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var team = await FindAsync(id, cancellationToken);
        if (team is null)
        {
            return null;
        }

        var memberIds = (await _members.ListAsync(cancellationToken: cancellationToken))
            .Where(member => member.TeamId == id)
            .Select(member => member.PlayerId)
            .ToHashSet();
        var members = PlayerDirectory.Search(
            (await _players.ListAsync(cancellationToken: cancellationToken)).Where(p => memberIds.Contains(p.Id)),
            query: null);
        var matches = (await _matches.ListAsync(cancellationToken: cancellationToken))
            .Where(match => match.TeamId == id)
            .OrderByDescending(match => match.StartsAt)
            .ToList();
        return new TeamDetail(team, members, matches);
    }

    /// <summary>Vrai si une autre équipe active porte déjà ce nom : un avertissement, jamais un blocage.</summary>
    public static bool HasSameName(IEnumerable<Team> teams, string? name, Guid? exceptId = null)
    {
        var cleaned = PlayerDirectory.CleanName(name);
        return cleaned.Length > 0 && teams.Any(team =>
            !team.IsArchived && team.Id != exceptId
            && string.Equals(PlayerDirectory.CleanName(team.Name), cleaned, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Crée une équipe ; la première équipe active devient la principale.</summary>
    /// <exception cref="ArgumentException">Nom vide ou trop long, sport ou couleur inconnus, format hors limites.</exception>
    public async Task<Team> CreateAsync(TeamInput input, CancellationToken cancellationToken = default)
    {
        var team = new Team();
        Apply(team, input);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            team.IsMain = !(await _teams.ListAsync(cancellationToken: cancellationToken))
                .Any(other => other.IsMain && !other.IsArchived);
            return await _teams.AddAsync(team, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <exception cref="ArgumentException">Saisie invalide.</exception>
    /// <exception cref="KeyNotFoundException">L'équipe n'existe pas ou est supprimée.</exception>
    public async Task<Team> UpdateAsync(Guid id, TeamInput input, CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var team = await RequireAsync(id, cancellationToken);
            Apply(team, input);
            return await _teams.UpdateAsync(team, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Archive l'équipe ; elle cesse d'être la principale.</summary>
    public Task<Team> ArchiveAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, team => { team.IsArchived = true; team.IsMain = false; }, cancellationToken);

    public Task<Team> RestoreAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, team => team.IsArchived = false, cancellationToken);

    /// <summary>Désigne l'équipe principale ; l'ancienne ne l'est plus.</summary>
    /// <exception cref="InvalidOperationException">L'équipe est archivée.</exception>
    public async Task<Team> SetMainAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var team = await RequireAsync(id, cancellationToken);
            if (team.IsArchived)
            {
                throw new InvalidOperationException("Une équipe archivée ne peut pas être la principale.");
            }

            foreach (var other in (await _teams.ListAsync(cancellationToken: cancellationToken))
                .Where(other => other.IsMain && other.Id != id))
            {
                other.IsMain = false;
                await _teams.UpdateAsync(other, cancellationToken);
            }

            team.IsMain = true;
            return await _teams.UpdateAsync(team, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Supprime logiquement l'équipe et son effectif, seulement si aucun match n'y est associé.</summary>
    /// <exception cref="InvalidOperationException">Des matchs sont associés à l'équipe.</exception>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            if ((await _matches.ListAsync(cancellationToken: cancellationToken)).Any(match => match.TeamId == id))
            {
                throw new InvalidOperationException("Cette équipe a des matchs : archive-la plutôt.");
            }

            var deleted = await _teams.DeleteAsync(id, cancellationToken);
            foreach (var member in (await _members.ListAsync(cancellationToken: cancellationToken))
                .Where(member => member.TeamId == id))
            {
                await _members.DeleteAsync(member.Id, cancellationToken);
            }

            return deleted;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// Fixe l'effectif : les joueurs donnés y sont, les autres n'y sont plus. Les joueurs inconnus ou supprimés sont
    /// ignorés ; rien n'est supprimé du répertoire.
    /// </summary>
    /// <exception cref="KeyNotFoundException">L'équipe n'existe pas ou est supprimée.</exception>
    public async Task SetMembersAsync(
        Guid teamId, IEnumerable<Guid> playerIds, CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            await RequireAsync(teamId, cancellationToken);
            var known = (await _players.ListAsync(cancellationToken: cancellationToken)).Select(p => p.Id).ToHashSet();
            var wanted = playerIds.Where(known.Contains).ToHashSet();

            var kept = new HashSet<Guid>();
            foreach (var member in (await _members.ListAsync(cancellationToken: cancellationToken))
                .Where(member => member.TeamId == teamId))
            {
                // Une ligne en trop (deux appareils ont ajouté le même joueur) est supprimée, sans effet visible.
                if (!wanted.Contains(member.PlayerId) || !kept.Add(member.PlayerId))
                {
                    await _members.DeleteAsync(member.Id, cancellationToken);
                }
            }

            foreach (var playerId in wanted.Except(kept))
            {
                await _members.AddAsync(new TeamMember { TeamId = teamId, PlayerId = playerId }, cancellationToken);
            }
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Ajoute un nouveau joueur au répertoire et à l'effectif de l'équipe.</summary>
    /// <exception cref="ArgumentException">Joueur invalide.</exception>
    /// <exception cref="KeyNotFoundException">L'équipe n'existe pas ou est supprimée.</exception>
    public async Task<Player> AddNewPlayerAsync(
        Guid teamId, PlayerInput input, CancellationToken cancellationToken = default)
    {
        await RequireAsync(teamId, cancellationToken);
        var player = await _directory.AddAsync(input, cancellationToken);
        await _members.AddAsync(new TeamMember { TeamId = teamId, PlayerId = player.Id }, cancellationToken);
        return player;
    }

    /// <summary>
    /// Le côté A d'un match reprend le nom et la couleur de l'équipe. Le match les garde tels qu'ils étaient : une
    /// équipe renommée ensuite ne change pas ses matchs passés.
    /// </summary>
    /// <exception cref="KeyNotFoundException">L'équipe ou le match est introuvable.</exception>
    public async Task ApplyToMatchAsync(Guid matchId, Guid teamId, CancellationToken cancellationToken = default)
    {
        var team = await RequireAsync(teamId, cancellationToken);
        await _lineups.SetTeamAsync(matchId, TeamSide.A, team.Name, team.ColorCode, cancellationToken);
    }

    private async Task<Team> ChangeAsync(Guid id, Action<Team> change, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var team = await RequireAsync(id, cancellationToken);
            change(team);
            return await _teams.UpdateAsync(team, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task<Team> RequireAsync(Guid id, CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException($"Aucune équipe active avec l'identifiant {id}.");

    private static void Apply(Team team, TeamInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var name = PlayerDirectory.CleanName(input.Name);
        if (name.Length is 0 or > Team.MaxNameLength)
        {
            throw new ArgumentException($"Le nom doit contenir de 1 à {Team.MaxNameLength} caractères.", nameof(input));
        }

        var sport = SportCatalog.Find(input.SportCode)
            ?? throw new ArgumentException($"Sport inconnu : « {input.SportCode} ».", nameof(input));
        if (!TeamColors.IsKnown(input.ColorCode))
        {
            throw new ArgumentException($"Couleur inconnue : « {input.ColorCode} ».", nameof(input));
        }

        if (input.PlayersPerSide is < Match.MinPlayersPerSide or > Match.MaxPlayersPerSide)
        {
            throw new ArgumentException(
                $"Le format va de {Match.MinPlayersPerSide} à {Match.MaxPlayersPerSide} joueurs par équipe.",
                nameof(input));
        }

        team.Name = name;
        team.SportCode = sport.Code;
        team.ColorCode = input.ColorCode;
        team.PlayersPerSide = input.PlayersPerSide;
    }
}
