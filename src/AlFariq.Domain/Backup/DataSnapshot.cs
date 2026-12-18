namespace AlFariq.Domain;

/// <summary>
/// Toutes les entités d'un appareil ou d'un fichier de sauvegarde (US-015), supprimées comprises : l'historique et
/// les suppressions doivent survivre à une restauration. Un nouveau type d'entité doit y être ajouté (un test le
/// vérifie).
/// </summary>
public sealed record DataSnapshot(
    IReadOnlyList<Profile> Profiles,
    IReadOnlyList<Player> Players,
    IReadOnlyList<Match> Matches,
    IReadOnlyList<MatchParticipant> Participants,
    IReadOnlyList<MatchSide> Sides,
    IReadOnlyList<MatchEvent> Events,
    IReadOnlyList<Team> Teams,
    IReadOnlyList<TeamMember> Members)
{
    public static DataSnapshot Empty { get; } = new([], [], [], [], [], [], [], []);

    /// <summary>Toutes les entités, tous types confondus.</summary>
    public IEnumerable<Entity> All() => Enumerable.Empty<Entity>()
        .Concat(Profiles)
        .Concat(Players)
        .Concat(Matches)
        .Concat(Participants)
        .Concat(Sides)
        .Concat(Events)
        .Concat(Teams)
        .Concat(Members);

    /// <summary>Le profil en usage, le plus ancien s'il y en avait plusieurs ; null sans profil.</summary>
    public Profile? ActiveProfile() => Profiles
        .Where(profile => !profile.IsDeleted)
        .OrderBy(profile => profile.CreatedAt)
        .ThenBy(profile => profile.Id)
        .FirstOrDefault();
}
