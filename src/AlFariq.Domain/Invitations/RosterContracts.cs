namespace AlFariq.Domain;

/// <summary>
/// Un joueur de l'effectif partagé (US-070, lot 2). Contrairement à la copie publiée, il a un identifiant et une
/// version : c'est ce qui permet de refuser une modification faite sur une ligne que quelqu'un d'autre a changée.
/// </summary>
/// <param name="Version">Compteur de la ligne ; chaque modification l'augmente de un.</param>
/// <param name="UpdatedByName">Le nom de celui qui l'a modifiée en dernier ; vide pour le propriétaire.</param>
public sealed record RosterMember(
    Guid Id,
    string Name,
    TeamRole Role,
    string? PositionCode,
    int Version,
    string? UpdatedByName,
    DateTimeOffset UpdatedAt);

/// <summary>L'effectif partagé d'une équipe, tel que le voit quelqu'un qui peut le modifier.</summary>
/// <param name="SportCode">Le sport de l'équipe : il fixe les postes proposés.</param>
/// <param name="Managed">Vrai quand l'effectif est géré ici : republier l'équipe ne le remplace plus.</param>
public sealed record RosterView(string SportCode, bool Managed, IReadOnlyList<RosterMember> Members);

/// <summary>Ajouter un joueur, ou modifier celui dont on a lu la version.</summary>
/// <param name="ExpectedVersion">La version lue ; ignorée à l'ajout.</param>
public sealed record RosterEditRequest(string Name, string? PositionCode, int ExpectedVersion = 0);

/// <summary>Les règles de l'effectif partagé.</summary>
public static class RosterRules
{
    /// <summary>Qui peut modifier l'effectif : le président (le propriétaire), l'entraîneur et l'organisateur.</summary>
    public static bool CanEdit(TeamRole role) => role is TeamRole.President or TeamRole.Coach or TeamRole.Organizer;

    /// <summary>Pourquoi la demande est refusée ; null si elle est valable.</summary>
    public static string? Validate(string sportCode, RosterEditRequest? request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > Player.MaxNameLength)
        {
            return "Le nom du joueur est vide ou trop long.";
        }

        if (request.PositionCode is not null
            && (SportCatalog.Find(sportCode) is not { } sport || !sport.HasPosition(request.PositionCode)))
        {
            return "Poste inconnu.";
        }

        return null;
    }
}
