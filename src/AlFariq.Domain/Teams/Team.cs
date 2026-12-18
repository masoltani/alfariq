namespace AlFariq.Domain;

/// <summary>
/// Une équipe que la personne suit d'un match à l'autre (US-034). Son effectif est porté par des
/// <see cref="TeamMember"/>, entités séparées pour limiter les conflits de synchronisation.
/// </summary>
public sealed class Team : Entity
{
    public const int MaxNameLength = 40;

    public string Name { get; set; } = "";

    /// <summary>Code de <see cref="SportCatalog"/>.</summary>
    public string SportCode { get; set; } = SportCatalog.FootballCode;

    /// <summary>Code de <see cref="TeamColors"/>.</summary>
    public string ColorCode { get; set; } = TeamColors.DefaultFor(TeamSide.A);

    /// <summary>Format habituel : nombre de joueurs par équipe.</summary>
    public int PlayersPerSide { get; set; }

    /// <summary>Une équipe archivée n'est plus proposée à la création d'un match mais reste dans l'historique.</summary>
    public bool IsArchived { get; set; }

    /// <summary>L'équipe présélectionnée à la création d'un match ; au plus une équipe active.</summary>
    public bool IsMain { get; set; }
}

/// <summary>
/// Un joueur du répertoire dans l'effectif d'une équipe. Retirer le joueur supprime logiquement cette ligne ; le
/// remettre en crée une nouvelle. Le joueur reste dans le répertoire et dans ses matchs passés.
/// </summary>
public sealed class TeamMember : Entity
{
    public Guid TeamId { get; set; }

    public Guid PlayerId { get; set; }

    /// <summary>Le rôle dans l'équipe (US-025) ; « joueur » pour les lignes plus anciennes.</summary>
    public TeamRole Role { get; set; } = TeamRole.Player;
}
