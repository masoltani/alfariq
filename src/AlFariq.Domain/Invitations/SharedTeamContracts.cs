namespace AlFariq.Domain;

/// <summary>
/// Un joueur de l'effectif tel que les membres le voient (US-067) : son nom, son rôle et son poste principal. Ni
/// niveau, ni notes, ni identifiant du répertoire de l'organisateur (RG-JOU-06).
/// </summary>
/// <param name="PositionCode">Le poste principal (code de <see cref="SportCatalog"/>) ; null s'il n'est pas renseigné.</param>
public sealed record SharedMember(string Name, TeamRole Role, string? PositionCode);

/// <summary>Un match à venir de l'équipe, tel que les membres le voient.</summary>
public sealed record SharedMatch(DateTimeOffset StartsAt, string? Location, int PlayersPerSide);

/// <summary>
/// L'instantané d'une équipe que l'organisateur publie pour ses membres (US-067). C'est une copie en lecture seule,
/// prise à un instant donné : elle ne change que lorsque l'organisateur la publie de nouveau.
/// </summary>
public sealed record TeamSnapshot(
    string Name,
    string SportCode,
    string ColorCode,
    int PlayersPerSide,
    IReadOnlyList<SharedMember> Members,
    IReadOnlyList<SharedMatch> Matches);

/// <summary>La publication a eu lieu à cet instant.</summary>
public sealed record SnapshotPublished(DateTimeOffset PublishedAt);

/// <summary>L'équipe que j'ai rejointe, vue par un membre.</summary>
/// <param name="InvitationId">Le lien par lequel j'ai rejoint l'équipe.</param>
/// <param name="PublishedAt">Quand l'organisateur a publié cet instantané.</param>
/// <param name="MyRole">
/// Mon rôle, tel que le serveur le garde (US-069) : jamais lu dans l'instantané, que l'organisateur écrit librement.
/// </param>
/// <param name="FixturesManaged">Le calendrier est géré sur le serveur (US-070) : <see cref="Team"/> en porte les matchs à venir.</param>
/// <param name="RosterManaged">L'effectif est géré sur le serveur (US-070) : <see cref="Team"/> le porte déjà.</param>
public sealed record SharedTeam(
    Guid InvitationId,
    TeamSnapshot Team,
    DateTimeOffset PublishedAt,
    TeamRole MyRole = TeamRole.Player,
    bool RosterManaged = false,
    bool FixturesManaged = false);

/// <summary>Les règles d'un instantané d'équipe (US-067).</summary>
public static class SharedTeamRules
{
    public const int MaxMembers = 200;
    public const int MaxMatches = 30;

    /// <summary>Taille maximale de l'instantané sérialisé : bien au-dessus d'une équipe réelle, bien sous un abus.</summary>
    public const int MaxJsonLength = 64 * 1024;

    /// <summary>Pourquoi l'instantané est refusé ; null s'il est valable.</summary>
    public static string? Validate(TeamSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return "Instantané vide.";
        }

        if (string.IsNullOrWhiteSpace(snapshot.Name) || snapshot.Name.Trim().Length > Team.MaxNameLength)
        {
            return "Le nom de l'équipe est vide ou trop long.";
        }

        if (SportCatalog.Find(snapshot.SportCode) is not { } sport)
        {
            return "Sport inconnu.";
        }

        if (!TeamColors.IsKnown(snapshot.ColorCode))
        {
            return "Couleur inconnue.";
        }

        if (snapshot.PlayersPerSide is < Match.MinPlayersPerSide or > Match.MaxPlayersPerSide)
        {
            return "Format hors limites.";
        }

        if (snapshot.Members is null || snapshot.Members.Count > MaxMembers)
        {
            return "Effectif trop grand.";
        }

        foreach (var member in snapshot.Members)
        {
            if (member is null || string.IsNullOrWhiteSpace(member.Name) || member.Name.Trim().Length > Player.MaxNameLength)
            {
                return "Nom de joueur vide ou trop long.";
            }

            if (!Enum.IsDefined(member.Role))
            {
                return "Rôle inconnu.";
            }

            if (member.PositionCode is not null && !sport.HasPosition(member.PositionCode))
            {
                return "Poste inconnu.";
            }
        }

        if (snapshot.Matches is null || snapshot.Matches.Count > MaxMatches)
        {
            return "Trop de matchs.";
        }

        foreach (var match in snapshot.Matches)
        {
            if (match is null
                || match.PlayersPerSide is < Match.MinPlayersPerSide or > Match.MaxPlayersPerSide
                || match.Location is { } location && location.Trim().Length > Match.MaxLocationLength)
            {
                return "Match invalide.";
            }
        }

        return null;
    }

    /// <summary>La même équipe avec les textes nettoyés (espaces de bord, lieux vides).</summary>
    public static TeamSnapshot Clean(TeamSnapshot snapshot) => snapshot with
    {
        Name = snapshot.Name.Trim(),
        Members = snapshot.Members
            .Select(member => member with { Name = member.Name.Trim() })
            .ToList(),
        Matches = snapshot.Matches
            .Select(match => match with
            {
                Location = string.IsNullOrWhiteSpace(match.Location) ? null : match.Location.Trim(),
            })
            .OrderBy(match => match.StartsAt)
            .ToList(),
    };
}
