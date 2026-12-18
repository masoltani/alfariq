namespace AlFariq.Domain;

/// <summary>
/// Les magasins locaux (un par type d'entité) que la synchronisation (US-022) envoie et reçoit. L'API refuse tout
/// autre nom. Un nouveau type d'entité doit y être ajouté, comme dans <see cref="DataSnapshot"/> (un test le vérifie).
/// </summary>
public static class SyncStores
{
    public const string Profiles = "profiles";
    public const string Players = "players";
    public const string Matches = "matches";
    public const string MatchParticipants = "match_participants";
    public const string MatchSides = "match_sides";
    public const string MatchEvents = "match_events";

    public const string Teams = "teams";
    public const string TeamMembers = "team_members";

    public static IReadOnlyList<string> All { get; } =
        [Profiles, Players, Matches, MatchParticipants, MatchSides, MatchEvents, Teams, TeamMembers];

    public static bool IsKnown(string? store) => store is not null && All.Contains(store);
}
