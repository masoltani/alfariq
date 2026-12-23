namespace AlFariq.Domain;

/// <summary>
/// Un match du calendrier partagé d'une équipe (US-070, lot 3). Comme un joueur de l'effectif partagé, il a un
/// identifiant et une version pour refuser une modification faite sur une ligne que quelqu'un d'autre a changée.
/// </summary>
public sealed record TeamFixture(
    Guid Id,
    DateTimeOffset StartsAt,
    string? Location,
    int PlayersPerSide,
    int Version,
    string? UpdatedByName,
    DateTimeOffset UpdatedAt);

/// <summary>Le calendrier partagé d'une équipe, tel que le voit quelqu'un qui peut le modifier.</summary>
/// <param name="Managed">Vrai quand le calendrier est géré ici : republier l'équipe ne le remplace plus.</param>
public sealed record FixtureView(bool Managed, IReadOnlyList<TeamFixture> Fixtures);

/// <summary>Ajouter un match, ou modifier celui dont on a lu la version.</summary>
/// <param name="ExpectedVersion">La version lue ; ignorée à l'ajout.</param>
public sealed record FixtureEditRequest(
    DateTimeOffset StartsAt, string? Location, int PlayersPerSide, int ExpectedVersion = 0);

/// <summary>Les règles du calendrier partagé.</summary>
public static class FixtureRules
{
    /// <summary>Pourquoi la demande est refusée ; null si elle est valable.</summary>
    public static string? Validate(FixtureEditRequest? request)
    {
        if (request is null
            || request.PlayersPerSide is < Match.MinPlayersPerSide or > Match.MaxPlayersPerSide
            || request.Location is { } location && location.Trim().Length > Match.MaxLocationLength)
        {
            return "Match invalide.";
        }

        return null;
    }
}
