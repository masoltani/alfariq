using AlFariq.Domain;
using AlFariq.Domain.Players;

namespace AlFariq.Application;

/// <summary>Saisie d'un joueur. Seul le nom est obligatoire.</summary>
public sealed record PlayerInput(string Name, string? PreferredPositionCode = null, int? Level = null)
{
    /// <summary>
    /// Postes favoris notés, le premier étant le principal (US-048). S'ils sont fournis, ils l'emportent sur
    /// <see cref="PreferredPositionCode"/> ; <c>null</c> garde le comportement à poste unique.
    /// </summary>
    public IReadOnlyList<PlayerPosition>? Positions { get; init; }
}

/// <summary>
/// Répertoire de joueurs (US-005). Les doublons de nom sont permis : l'interface se contente d'avertir
/// (<see cref="PlayerDirectory.HasSameName"/>).
/// </summary>
/// <remarks>
/// Le joueur lié au profil (« moi ») tient son nom et son poste du profil : seul son niveau se modifie ici,
/// et il ne s'archive pas.
/// </remarks>
public sealed class PlayerService
{
    private readonly IRepository<Player> _players;

    public PlayerService(IRepository<Player> players) => _players = players;

    /// <summary>Tous les joueurs du répertoire, archivés compris.</summary>
    public Task<IReadOnlyList<Player>> ListAsync(CancellationToken cancellationToken = default) =>
        _players.ListAsync(cancellationToken: cancellationToken);

    /// <summary>Les joueurs à proposer dans une sélection : non archivés, triés par nom.</summary>
    public async Task<IReadOnlyList<Player>> ListSelectableAsync(CancellationToken cancellationToken = default)
    {
        var players = await ListAsync(cancellationToken);
        return PlayerDirectory.Search(players.Where(player => !player.IsArchived), query: null);
    }

    /// <summary>
    /// Un joueur par son identifiant, même archivé. Pour l'historique d'un match, <paramref name="includeDeleted"/>
    /// retrouve aussi un joueur supprimé.
    /// </summary>
    public Task<Player?> FindAsync(Guid id, bool includeDeleted = false, CancellationToken cancellationToken = default) =>
        _players.GetAsync(id, includeDeleted, cancellationToken);

    /// <exception cref="ArgumentException">
    /// Nom vide ou trop long, poste inconnu ou en double, plus de cinq postes, note ou niveau hors de 1 à 5.
    /// </exception>
    public async Task<Player> AddAsync(PlayerInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var player = new Player();
        ApplyIdentity(player, input);
        ApplyLevel(player, input.Level);
        return await _players.AddAsync(player, cancellationToken);
    }

    /// <exception cref="ArgumentException">
    /// Nom vide ou trop long, poste inconnu ou en double, plus de cinq postes, note ou niveau hors de 1 à 5.
    /// </exception>
    /// <exception cref="KeyNotFoundException">Le joueur n'existe pas ou est supprimé.</exception>
    public async Task<Player> UpdateAsync(Guid id, PlayerInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var player = await RequireAsync(id, cancellationToken);
        if (player.ProfileId is null)
        {
            ApplyIdentity(player, input);
        }
        else if (input.Positions is not null)
        {
            // Le nom et le poste principal viennent du profil ; les autres postes et les notes se règlent ici.
            ValidatePositions(input.Positions);
            player.SetPositions(input.Positions);
        }

        ApplyLevel(player, input.Level);
        return await _players.UpdateAsync(player, cancellationToken);
    }

    /// <summary>Archive un joueur ou le réactive.</summary>
    /// <exception cref="InvalidOperationException">On tente d'archiver le joueur lié au profil.</exception>
    /// <exception cref="KeyNotFoundException">Le joueur n'existe pas ou est supprimé.</exception>
    public async Task<Player> SetArchivedAsync(Guid id, bool archived, CancellationToken cancellationToken = default)
    {
        var player = await RequireAsync(id, cancellationToken);
        if (archived && player.ProfileId is not null)
        {
            throw new InvalidOperationException("Le joueur lié au profil ne peut pas être archivé.");
        }

        player.IsArchived = archived;
        return await _players.UpdateAsync(player, cancellationToken);
    }

    /// <summary>
    /// Relie un joueur du répertoire au compte d'une personne entrée par invitation (US-028). Le joueur garde son
    /// identifiant, donc son historique. Sans effet si c'est déjà lui.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Le joueur est la personne du profil, il est déjà relié à un autre compte, ou ce compte est déjà relié à un autre
    /// joueur.
    /// </exception>
    /// <exception cref="ArgumentException">Identifiant de compte vide.</exception>
    /// <exception cref="KeyNotFoundException">Le joueur n'existe pas ou est supprimé.</exception>
    public async Task<Player> LinkAccountAsync(Guid playerId, Guid accountId, CancellationToken cancellationToken = default)
    {
        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("Compte inconnu.", nameof(accountId));
        }

        var player = await RequireAsync(playerId, cancellationToken);
        if (player.AccountId == accountId)
        {
            return player;
        }

        if (player.ProfileId is not null)
        {
            throw new InvalidOperationException("Le joueur lié au profil ne se relie pas à un autre compte.");
        }

        if (player.AccountId is not null)
        {
            throw new InvalidOperationException("Ce joueur est déjà relié à un autre compte.");
        }

        var others = await _players.ListAsync(cancellationToken: cancellationToken);
        if (others.Any(other => other.Id != playerId && other.AccountId == accountId))
        {
            throw new InvalidOperationException("Ce compte est déjà relié à un autre joueur.");
        }

        player.AccountId = accountId;
        return await _players.UpdateAsync(player, cancellationToken);
    }

    /// <summary>Défait la liaison d'un joueur avec un compte ; le joueur et son historique restent.</summary>
    /// <exception cref="KeyNotFoundException">Le joueur n'existe pas ou est supprimé.</exception>
    public async Task<Player> UnlinkAccountAsync(Guid playerId, CancellationToken cancellationToken = default)
    {
        var player = await RequireAsync(playerId, cancellationToken);
        if (player.AccountId is null)
        {
            return player;
        }

        player.AccountId = null;
        return await _players.UpdateAsync(player, cancellationToken);
    }

    private async Task<Player> RequireAsync(Guid id, CancellationToken cancellationToken) =>
        await _players.GetAsync(id, cancellationToken: cancellationToken)
        ?? throw new KeyNotFoundException($"Aucun joueur actif avec l'identifiant {id}.");

    private static void ApplyIdentity(Player player, PlayerInput input)
    {
        var name = PlayerDirectory.CleanName(input.Name);
        if (name.Length == 0 || name.Length > Player.MaxNameLength)
        {
            throw new ArgumentException(
                $"Le nom doit contenir de 1 à {Player.MaxNameLength} caractères.", nameof(input));
        }

        var positions = input.Positions ?? ToPositions(input.PreferredPositionCode);
        ValidatePositions(positions);

        player.Name = name;
        ApplyPositions(player, input, positions);
    }

    // Sans liste fournie, l'ancien poste unique garde sa note actuelle s'il ne change pas.
    private static void ApplyPositions(Player player, PlayerInput input, IReadOnlyList<PlayerPosition> positions)
    {
        if (input.Positions is null && positions.Count == 1 && player.Positions.Count > 0)
        {
            player.MakeMainPosition(positions[0].Code);
            return;
        }

        player.SetPositions(positions);
    }

    private static IReadOnlyList<PlayerPosition> ToPositions(string? positionCode) =>
        positionCode is null ? [] : [new PlayerPosition(positionCode)];

    private static void ValidatePositions(IReadOnlyList<PlayerPosition> positions)
    {
        if (positions.Count > Player.MaxPositions)
        {
            throw new ArgumentException($"Un joueur a au plus {Player.MaxPositions} postes.", nameof(positions));
        }

        foreach (var position in positions)
        {
            if (!SportCatalog.IsKnownPosition(position.Code))
            {
                throw new ArgumentException($"Poste inconnu : « {position.Code} ».", nameof(positions));
            }

            if (!PlayerPosition.IsValidRating(position.Rating))
            {
                throw new ArgumentException(
                    $"La note d'un poste va de {PlayerPosition.MinRating} à {PlayerPosition.MaxRating}.",
                    nameof(positions));
            }
        }

        if (positions.Select(position => position.Code).Distinct().Count() != positions.Count)
        {
            throw new ArgumentException("Un poste ne peut figurer qu'une fois.", nameof(positions));
        }
    }

    private static void ApplyLevel(Player player, int? level)
    {
        if (level is < Player.MinLevel or > Player.MaxLevel)
        {
            throw new ArgumentException(
                $"Le niveau doit être compris entre {Player.MinLevel} et {Player.MaxLevel}.", nameof(level));
        }

        player.Level = level;
    }
}
