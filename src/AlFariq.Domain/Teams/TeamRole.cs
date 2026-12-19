using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>
/// Le rôle d'un membre dans une équipe (US-025). Le rôle dépend de l'équipe, pas du compte : la même personne peut être
/// présidente d'une équipe et simple joueuse d'une autre. L'ordre va du moins au plus de responsabilités.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<TeamRole>))]
public enum TeamRole
{
    Player = 0,
    Organizer = 1,
    Coach = 2,
    President = 3,
}

/// <summary>
/// Ce que je peux faire dans une équipe, selon mon rôle. Une équipe sans président (créée avant l'US-025, ou sans
/// profil sur l'appareil) reste ouverte : l'appareil n'a qu'un utilisateur et personne n'a de droits à défendre.
/// </summary>
/// <param name="HasPresident">L'équipe a un président.</param>
/// <param name="MyRole">Mon rôle dans l'équipe ; null si je n'y suis pas.</param>
public readonly record struct TeamAccess(bool HasPresident, TeamRole? MyRole)
{
    /// <summary>Modifier la composition de l'équipe : le président et l'entraîneur.</summary>
    public bool CanEditSquad => !HasPresident || MyRole is TeamRole.President or TeamRole.Coach;

    /// <summary>Inviter par lien : le président, l'entraîneur et l'organisateur.</summary>
    public bool CanInvite => !HasPresident || MyRole is TeamRole.President or TeamRole.Coach or TeamRole.Organizer;

    /// <summary>Modifier l'équipe, les rôles, l'archiver ou la supprimer : le président.</summary>
    public bool CanManageTeam => !HasPresident || MyRole is TeamRole.President;
}
