using AlFariq.Application.Invitations;
using AlFariq.Domain;

namespace AlFariq.Application.Sharing;

/// <summary>Ce qui a changé sur le serveur dans l'équipe partagée, vu depuis l'appareil du propriétaire (US-070, lot 4).</summary>
public enum SharedChangeKind
{
    /// <summary>Un joueur est dans l'effectif partagé et pas dans l'équipe de l'appareil.</summary>
    PlayerAdded,

    /// <summary>Un joueur de l'appareil porte un autre nom sur le serveur.</summary>
    PlayerRenamed,

    /// <summary>Un joueur relié à l'effectif partagé n'y est plus.</summary>
    PlayerRemoved,

    /// <summary>Un match est dans le calendrier partagé et pas dans l'appareil.</summary>
    FixtureAdded,

    /// <summary>Un match de l'appareil a une autre date, un autre lieu ou un autre format sur le serveur.</summary>
    FixtureChanged,

    /// <summary>Un match relié au calendrier partagé n'y est plus.</summary>
    FixtureRemoved,
}

/// <summary>Les valeurs d'un match du calendrier, pour comparer l'appareil et le serveur.</summary>
public sealed record FixtureValues(DateTimeOffset StartsAt, string? Location, int PlayersPerSide);

/// <summary>Un changement que le propriétaire peut importer ou ignorer.</summary>
/// <param name="Key">
/// Identifie le changement. Il change quand la ligne du serveur change (sa version), si bien qu'un changement ignoré
/// ne revient que si quelqu'un modifie encore la ligne.
/// </param>
/// <param name="ServerId">La ligne du serveur concernée.</param>
/// <param name="LocalId">Le joueur ou le match de l'appareil concerné ; null pour un ajout.</param>
/// <param name="Name">Le nom du joueur (nouveau nom pour un changement de nom).</param>
/// <param name="OldName">Son nom actuel sur l'appareil, pour un changement de nom.</param>
/// <param name="Fixture">Les valeurs du serveur pour un match.</param>
/// <param name="OldFixture">Les valeurs actuelles de l'appareil, pour un changement de match.</param>
/// <param name="ByName">Qui a fait le changement sur le serveur ; null pour le propriétaire.</param>
public sealed record SharedChange(
    string Key,
    SharedChangeKind Kind,
    Guid ServerId,
    Guid? LocalId,
    string? Name,
    string? OldName,
    FixtureValues? Fixture,
    FixtureValues? OldFixture,
    string? ByName,
    string? PositionCode = null);

/// <summary>
/// Les liens gardés sur l'appareil entre les lignes du serveur et celles du répertoire : sans eux, rien ne dirait que
/// « Karim » du serveur est le « Karim » de l'appareil. Jamais synchronisés.
/// </summary>
public sealed class SharedLinks
{
    /// <summary>Ligne de l'effectif du serveur → joueur de l'appareil.</summary>
    public Dictionary<Guid, Guid> Players { get; set; } = [];

    /// <summary>Ligne du calendrier du serveur → match de l'appareil.</summary>
    public Dictionary<Guid, Guid> Fixtures { get; set; } = [];

    /// <summary>Les clés des changements que le propriétaire a choisi d'ignorer.</summary>
    public List<string> Ignored { get; set; } = [];
}

/// <summary>Garde les liens d'une équipe sur l'appareil, par compte (US-070, lot 4).</summary>
public interface ISharedLinkStore
{
    Task<SharedLinks> LoadAsync(Guid teamId, CancellationToken cancellationToken = default);

    Task SaveAsync(Guid teamId, SharedLinks links, CancellationToken cancellationToken = default);
}

/// <summary>Ce que le serveur a changé, et les liens à garder.</summary>
public sealed record SharedChangeSet(IReadOnlyList<SharedChange> Changes, SharedLinks Links, bool LinksChanged);

/// <summary>
/// Compare l'équipe de l'appareil à l'effectif et au calendrier gérés sur le serveur (US-070, lot 4). Sans effet de
/// bord, hors les liens qu'il crée en reconnaissant un joueur ou un match par son nom ou sa date.
/// </summary>
public static class SharedChangeDetector
{
    public static SharedChangeSet Detect(
        IReadOnlyList<Player> members,
        IReadOnlyDictionary<Guid, TeamRole> roles,
        IReadOnlyList<Match> matches,
        RosterView? roster,
        FixtureView? fixtures,
        SharedLinks links)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(links);

        var changes = new List<SharedChange>();
        var before = links.Players.Count + links.Fixtures.Count;
        var touched = false;

        if (roster is { Managed: true })
        {
            touched |= DetectPlayers(members, roles, roster, links, changes);
        }

        if (fixtures is { Managed: true })
        {
            touched |= DetectFixtures(matches, fixtures, links, changes);
        }

        // Un changement ignoré dont la ligne a changé ou disparu n'a plus de raison d'être gardé.
        var keys = changes.Select(change => change.Key).ToHashSet();
        var ignored = links.Ignored.Where(keys.Contains).ToList();
        touched |= ignored.Count != links.Ignored.Count;
        links.Ignored = ignored;

        var visible = changes.Where(change => !ignored.Contains(change.Key)).ToList();
        return new SharedChangeSet(visible, links, touched || before != links.Players.Count + links.Fixtures.Count);
    }

    /// <summary>Même nom, sans tenir compte des espaces ni de la casse.</summary>
    public static bool SameName(string? a, string? b) =>
        string.Equals(PlayerDirectory.CleanName(a), PlayerDirectory.CleanName(b), StringComparison.CurrentCultureIgnoreCase);

    private static bool DetectPlayers(
        IReadOnlyList<Player> members,
        IReadOnlyDictionary<Guid, TeamRole> roles,
        RosterView roster,
        SharedLinks links,
        List<SharedChange> changes)
    {
        var touched = false;
        var byId = members.ToDictionary(player => player.Id);
        var rowIds = roster.Members.Select(row => row.Id).ToHashSet();

        // Un lien vers un joueur qui n'est plus dans l'équipe de l'appareil ne sert plus.
        foreach (var stale in links.Players.Where(link => !byId.ContainsKey(link.Value)).Select(link => link.Key).ToList())
        {
            links.Players.Remove(stale);
            touched = true;
        }

        var linked = links.Players.Values.ToHashSet();
        foreach (var row in roster.Members)
        {
            Player? local = null;
            if (links.Players.TryGetValue(row.Id, out var linkedId))
            {
                local = byId[linkedId];
            }
            else if (members.FirstOrDefault(player => !linked.Contains(player.Id) && SameName(player.Name, row.Name)) is { } match)
            {
                // Première rencontre : l'effectif du serveur vient de la copie publiée, les noms se retrouvent.
                links.Players[row.Id] = match.Id;
                linked.Add(match.Id);
                local = match;
                touched = true;
            }

            if (local is null)
            {
                changes.Add(new SharedChange(
                    $"{SharedChangeKind.PlayerAdded}:{row.Id}:{row.Version}", SharedChangeKind.PlayerAdded, row.Id, null,
                    row.Name, null, null, null, row.UpdatedByName, row.PositionCode));
            }
            else if (!SameName(local.Name, row.Name))
            {
                changes.Add(new SharedChange(
                    $"{SharedChangeKind.PlayerRenamed}:{row.Id}:{row.Version}", SharedChangeKind.PlayerRenamed, row.Id, local.Id,
                    row.Name, local.Name, null, null, row.UpdatedByName));
            }
        }

        // Le président ne quitte pas l'équipe sans l'avoir transmise : son retrait n'est pas proposé.
        foreach (var (rowId, playerId) in links.Players.Where(link => !rowIds.Contains(link.Key)))
        {
            if (roles.GetValueOrDefault(playerId, TeamRole.Player) == TeamRole.President)
            {
                continue;
            }

            changes.Add(new SharedChange(
                $"{SharedChangeKind.PlayerRemoved}:{rowId}", SharedChangeKind.PlayerRemoved, rowId, playerId,
                byId[playerId].Name, null, null, null, null));
        }

        return touched;
    }

    private static bool DetectFixtures(
        IReadOnlyList<Match> matches, FixtureView fixtures, SharedLinks links, List<SharedChange> changes)
    {
        var touched = false;
        var planned = matches.Where(match => match.Status == MatchStatus.Planned).ToDictionary(match => match.Id);
        var rowIds = fixtures.Fixtures.Select(row => row.Id).ToHashSet();

        foreach (var stale in links.Fixtures.Where(link => !planned.ContainsKey(link.Value)).Select(link => link.Key).ToList())
        {
            links.Fixtures.Remove(stale);
            touched = true;
        }

        var linked = links.Fixtures.Values.ToHashSet();
        foreach (var row in fixtures.Fixtures)
        {
            Match? local = null;
            if (links.Fixtures.TryGetValue(row.Id, out var linkedId))
            {
                local = planned[linkedId];
            }
            else if (planned.Values.FirstOrDefault(match => !linked.Contains(match.Id) && match.StartsAt == row.StartsAt) is { } match)
            {
                links.Fixtures[row.Id] = match.Id;
                linked.Add(match.Id);
                local = match;
                touched = true;
            }

            var values = new FixtureValues(row.StartsAt, NullIfEmpty(row.Location), row.PlayersPerSide);
            if (local is null)
            {
                changes.Add(new SharedChange(
                    $"{SharedChangeKind.FixtureAdded}:{row.Id}:{row.Version}", SharedChangeKind.FixtureAdded, row.Id, null,
                    null, null, values, null, row.UpdatedByName));
                continue;
            }

            var current = new FixtureValues(local.StartsAt, NullIfEmpty(local.Location), local.PlayersPerSide);
            if (current != values)
            {
                changes.Add(new SharedChange(
                    $"{SharedChangeKind.FixtureChanged}:{row.Id}:{row.Version}", SharedChangeKind.FixtureChanged, row.Id, local.Id,
                    null, null, values, current, row.UpdatedByName));
            }
        }

        foreach (var (rowId, matchId) in links.Fixtures.Where(link => !rowIds.Contains(link.Key)))
        {
            var local = planned[matchId];
            changes.Add(new SharedChange(
                $"{SharedChangeKind.FixtureRemoved}:{rowId}", SharedChangeKind.FixtureRemoved, rowId, matchId,
                null, null, null, new FixtureValues(local.StartsAt, NullIfEmpty(local.Location), local.PlayersPerSide), null));
        }

        return touched;
    }

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>Ce que l'import a fait : le nombre de changements appliqués et les clés de ceux qui ont échoué.</summary>
public sealed record SharedApplyResult(int Applied, IReadOnlyList<string> Failed);

/// <summary>
/// Le propriétaire voit ce que les autres ont changé dans l'équipe partagée et choisit d'en importer certains,
/// d'ignorer les autres (US-070, lot 4). Rien ne change dans le répertoire sans son accord.
/// </summary>
public sealed class SharedChangeService
{
    private readonly IInvitationService _invitations;
    private readonly ISharedLinkStore _links;
    private readonly TeamService _teams;
    private readonly PlayerService _players;
    private readonly MatchService _matches;
    private readonly TimeProvider _clock;

    public SharedChangeService(
        IInvitationService invitations,
        ISharedLinkStore links,
        TeamService teams,
        PlayerService players,
        MatchService matches,
        TimeProvider clock)
    {
        _invitations = invitations;
        _links = links;
        _teams = teams;
        _players = players;
        _matches = matches;
        _clock = clock;
    }

    /// <summary>Les changements du serveur que l'appareil n'a pas encore ; le problème si le serveur n'a pas pu être lu.</summary>
    public async Task<InvitationResult<IReadOnlyList<SharedChange>>> PendingAsync(
        Guid teamId, CancellationToken cancellationToken = default)
    {
        var read = await ReadAsync(teamId, cancellationToken);
        return read.Succeeded
            ? InvitationResult<IReadOnlyList<SharedChange>>.Success(read.Value!.Changes)
            : InvitationResult<IReadOnlyList<SharedChange>>.Failure(read.Problem!.Value);
    }

    private async Task<InvitationResult<SharedChangeSet>> ReadAsync(Guid teamId, CancellationToken cancellationToken)
    {
        var detail = await _teams.GetDetailAsync(teamId, cancellationToken);
        if (detail is null)
        {
            return InvitationResult<SharedChangeSet>.Success(new SharedChangeSet([], new SharedLinks(), false));
        }

        var target = RosterTarget.OfTeam(teamId);
        var roster = await _invitations.GetRosterAsync(target, cancellationToken, peek: true);
        var fixtures = await _invitations.GetFixturesAsync(target, cancellationToken, peek: true);

        // Tant que rien n'est publié (not_published) ou que l'équipe n'est pas partagée, il n'y a rien à importer.
        if (roster.Problem is { } rosterProblem && rosterProblem != InvitationProblem.NotPublished)
        {
            return InvitationResult<SharedChangeSet>.Failure(rosterProblem);
        }

        if (fixtures.Problem is { } fixturesProblem && fixturesProblem != InvitationProblem.NotPublished)
        {
            return InvitationResult<SharedChangeSet>.Failure(fixturesProblem);
        }

        var links = await _links.LoadAsync(teamId, cancellationToken);
        var set = SharedChangeDetector.Detect(
            detail.Members, detail.Roles, detail.Matches, roster.Value, fixtures.Value, links);
        if (set.LinksChanged)
        {
            await _links.SaveAsync(teamId, set.Links, cancellationToken);
        }

        return InvitationResult<SharedChangeSet>.Success(set);
    }

    /// <summary>Importe les changements choisis (par clé) ; les autres restent à décider.</summary>
    public async Task<SharedApplyResult> ApplyAsync(
        Guid teamId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        var read = await ReadAsync(teamId, cancellationToken);
        if (!read.Succeeded)
        {
            return new SharedApplyResult(0, [.. keys]);
        }

        var links = read.Value!.Links;
        var applied = 0;
        var failed = new List<string>();
        foreach (var change in read.Value.Changes.Where(change => keys.Contains(change.Key)))
        {
            try
            {
                await ApplyOneAsync(teamId, change, links, cancellationToken);
                applied++;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                or KeyNotFoundException)
            {
                // Refusé par les règles de l'appareil (président, nom, match terminé) : on le laisse à décider.
                failed.Add(change.Key);
            }
        }

        await _links.SaveAsync(teamId, links, cancellationToken);
        return new SharedApplyResult(applied, failed);
    }

    /// <summary>Ignore les changements choisis : ils ne reviennent que si la ligne du serveur change encore.</summary>
    public async Task IgnoreAsync(Guid teamId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        var links = await _links.LoadAsync(teamId, cancellationToken);
        links.Ignored = [.. links.Ignored.Union(keys)];
        await _links.SaveAsync(teamId, links, cancellationToken);
    }

    private async Task ApplyOneAsync(Guid teamId, SharedChange change, SharedLinks links, CancellationToken cancellationToken)
    {
        switch (change.Kind)
        {
            case SharedChangeKind.PlayerAdded:
                var player = await AddPlayerAsync(teamId, change, cancellationToken);
                links.Players[change.ServerId] = player.Id;
                break;
            case SharedChangeKind.PlayerRenamed:
                var existing = await _players.FindAsync(change.LocalId!.Value, cancellationToken: cancellationToken)
                    ?? throw new KeyNotFoundException();
                await _players.UpdateAsync(
                    existing.Id,
                    new PlayerInput(change.Name!, null, existing.Level) { Positions = existing.Positions },
                    cancellationToken);
                break;
            case SharedChangeKind.PlayerRemoved:
                var detail = await _teams.GetDetailAsync(teamId, cancellationToken) ?? throw new KeyNotFoundException();
                await _teams.SetMembersAsync(
                    teamId,
                    detail.Members.Select(member => member.Id).Where(id => id != change.LocalId),
                    cancellationToken);
                links.Players.Remove(change.ServerId);
                break;
            case SharedChangeKind.FixtureAdded:
                var team = await _teams.FindAsync(teamId, cancellationToken) ?? throw new KeyNotFoundException();
                var created = await _matches.CreateAsync(
                    InputOf(change.Fixture!, team.SportCode, teamId, MatchMode.SingleTeam), null, cancellationToken);
                links.Fixtures[change.ServerId] = created.Id;
                break;
            case SharedChangeKind.FixtureChanged:
                var current = await _matches.GetInputAsync(change.LocalId!.Value, cancellationToken)
                    ?? throw new KeyNotFoundException();
                var next = InputOf(change.Fixture!, current.SportCode, teamId, current.Mode);
                await _matches.UpdateAsync(
                    change.LocalId.Value, current with { Date = next.Date, Time = next.Time, PlayersPerSide = next.PlayersPerSide, Location = next.Location },
                    cancellationToken);
                break;
            case SharedChangeKind.FixtureRemoved:
                await _matches.CancelAsync(change.LocalId!.Value, "Retiré du calendrier partagé", cancellationToken);
                links.Fixtures.Remove(change.ServerId);
                break;
        }
    }

    private async Task<Player> AddPlayerAsync(Guid teamId, SharedChange change, CancellationToken cancellationToken)
    {
        try
        {
            return await _teams.AddNewPlayerAsync(teamId, new PlayerInput(change.Name!, change.PositionCode), cancellationToken);
        }
        catch (ArgumentException) when (change.PositionCode is not null)
        {
            // Poste inconnu de l'appareil : on garde le joueur, sans poste.
            return await _teams.AddNewPlayerAsync(teamId, new PlayerInput(change.Name!), cancellationToken);
        }
    }

    private MatchInput InputOf(FixtureValues values, string sportCode, Guid teamId, MatchMode mode)
    {
        var local = MatchSchedule.ToLocal(values.StartsAt, _clock.LocalTimeZone);
        return new MatchInput(
            DateOnly.FromDateTime(local),
            TimeOnly.FromDateTime(local),
            values.PlayersPerSide,
            sportCode,
            Location: values.Location,
            Mode: mode,
            TeamId: teamId);
    }
}
