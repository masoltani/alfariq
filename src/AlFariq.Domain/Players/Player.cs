using AlFariq.Domain.Players;

namespace AlFariq.Domain;

/// <summary>Joueur du répertoire (US-005).</summary>
public sealed class Player : Entity
{
    public const int MaxNameLength = Profile.MaxNicknameLength;

    /// <summary>Nombre maximal de postes favoris.</summary>
    public const int MaxPositions = 5;

    public const int MinLevel = 1;

    public const int MaxLevel = 5;

    private List<PlayerPosition> _positions = [];

    /// <summary>Prénom, nom ou pseudo (obligatoire, pas forcément unique).</summary>
    public string Name { get; set; } = "";

    /// <summary>Poste principal : le premier de <see cref="Positions"/> quand la liste existe (US-048).</summary>
    public string? PreferredPositionCode { get; set; }

    /// <summary>
    /// Postes favoris notés, le premier étant le principal (US-048). Vide pour un joueur enregistré avant
    /// US-048 : voir <see cref="GetRatedPositions"/>.
    /// </summary>
    public List<PlayerPosition> Positions
    {
        get => _positions;
        set => _positions = value ?? [];
    }

    /// <summary>Niveau perçu par l'organisateur, de <see cref="MinLevel"/> à <see cref="MaxLevel"/> ; null s'il n'est pas renseigné.</summary>
    public int? Level { get; set; }

    /// <summary>Un joueur archivé n'est plus proposé dans les sélections mais reste dans l'historique.</summary>
    public bool IsArchived { get; set; }

    /// <summary>Renseigné quand ce joueur est la personne du profil ; null pour les autres.</summary>
    public Guid? ProfileId { get; set; }

    /// <summary>
    /// Le compte de la personne que ce joueur représente (US-028), quand l'organisateur l'a reliée à un invité ; null
    /// sinon. Le joueur garde son identifiant : son historique ne bouge pas.
    /// </summary>
    public Guid? AccountId { get; set; }

    /// <summary>
    /// Les postes notés du joueur, principal en tête. Un joueur sans liste mais avec un poste préféré
    /// (données d'avant US-048) a ce poste noté <see cref="PlayerPosition.DefaultRating"/>.
    /// </summary>
    public IReadOnlyList<PlayerPosition> GetRatedPositions()
    {
        if (Positions.Count > 0)
        {
            return Positions;
        }

        return PreferredPositionCode is null ? [] : [new PlayerPosition(PreferredPositionCode)];
    }

    /// <summary>Remplace les postes ; le premier devient le poste principal.</summary>
    public void SetPositions(IEnumerable<PlayerPosition> positions)
    {
        Positions = positions.Select(position => new PlayerPosition(position.Code, position.Rating)).ToList();
        PreferredPositionCode = Positions.Count > 0 ? Positions[0].Code : null;
    }

    /// <summary>
    /// Place un poste en tête (poste du profil). S'il est déjà dans la liste, il garde sa note ; sinon il est
    /// ajouté noté <see cref="PlayerPosition.DefaultRating"/>, et le dernier poste cède sa place si la liste
    /// est pleine.
    /// Avec <c>null</c>, une liste saisie reste telle quelle ; sans liste, le poste préféré est effacé.
    /// </summary>
    public void MakeMainPosition(string? positionCode)
    {
        var list = Positions.Select(position => new PlayerPosition(position.Code, position.Rating)).ToList();
        if (positionCode is null && list.Count == 0)
        {
            PreferredPositionCode = null;
            return;
        }

        if (positionCode is not null)
        {
            var existing = list.FirstOrDefault(position => position.Code == positionCode);
            if (existing is null)
            {
                existing = new PlayerPosition(positionCode);
            }
            else
            {
                list.Remove(existing);
            }

            list.Insert(0, existing);
            if (list.Count > MaxPositions)
            {
                list.RemoveRange(MaxPositions, list.Count - MaxPositions);
            }
        }

        SetPositions(list);
    }
}
