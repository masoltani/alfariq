namespace AlFariq.Domain;

/// <summary>
/// Le match tel que les invités le voient (US-068) : une copie en lecture seule prise par l'organisateur. Comme pour
/// l'équipe (US-067), rien de privé n'y entre : ni notes, ni niveaux, ni identifiants du répertoire (RG-JOU-06).
/// </summary>
/// <param name="StartsAt">Le début, avec le décalage du lieu de saisie.</param>
/// <param name="SingleTeam">Vrai pour un match d'une seule équipe : une seule équipe de joueurs est attendue.</param>
/// <param name="Status">Prévu, terminé ou annulé.</param>
/// <param name="LinkedAccounts">
/// Les comptes des joueurs inscrits qui sont reliés à un invité (US-028) : leur « Je viens » ne prend pas une seconde place.
/// </param>
/// <param name="Players">
/// Les noms des joueurs inscrits par l'organisateur, par ordre alphabétique. Les réponses « Je viens » viendront avec
/// l'US-027 : en attendant, ce sont les joueurs inscrits qui comptent.
/// </param>
public sealed record MatchSnapshot(
    DateTimeOffset StartsAt,
    int DurationMinutes,
    string SportCode,
    int PlayersPerSide,
    bool SingleTeam,
    string? Location,
    MatchStatus Status,
    IReadOnlyList<string> Players,
    int MaybeHoursBefore = RsvpRules.DefaultMaybeHours,
    MaybeAction MaybeAction = MaybeAction.Remind,
    bool ShowAnswers = false,
    bool AutoPromote = true,
    IReadOnlyList<Guid>? LinkedAccounts = null)
{
    /// <summary>Le nombre de joueurs attendus.</summary>
    public int Expected => (SingleTeam ? 1 : 2) * PlayersPerSide;

    /// <summary>Les places qui restent ; jamais négatif.</summary>
    public int PlacesLeft => Math.Max(0, Expected - Players.Count);
}

/// <summary>Le match que j'ai rejoint, vu par un invité.</summary>
/// <param name="InvitationId">Le lien par lequel j'ai rejoint le match.</param>
/// <param name="PublishedAt">Quand l'organisateur a publié cette copie.</param>
/// <param name="Rsvp">Les réponses (US-027) ; null pour une copie qui n'en a pas.</param>
public sealed record SharedMatchView(
    Guid InvitationId, MatchSnapshot Match, DateTimeOffset PublishedAt, MatchRsvp? Rsvp = null)
{
    /// <summary>Les places qui restent : celles de l'organisateur et les « Je viens » comptent, jamais moins de zéro.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int PlacesLeft => Math.Max(0, Match.PlacesLeft - (Rsvp?.Yes ?? 0));
}

/// <summary>Les règles d'une copie de match (US-068).</summary>
public static class SharedMatchRules
{
    public const int MaxPlayers = Match.MaxPlayersPerSide * 2;

    /// <summary>Pourquoi la copie est refusée ; null si elle est valable.</summary>
    public static string? Validate(MatchSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return "Copie vide.";
        }

        if (SportCatalog.Find(snapshot.SportCode) is null)
        {
            return "Sport inconnu.";
        }

        if (snapshot.PlayersPerSide is < Match.MinPlayersPerSide or > Match.MaxPlayersPerSide)
        {
            return "Format hors limites.";
        }

        if (snapshot.DurationMinutes is < Match.MinDurationMinutes or > Match.MaxDurationMinutes)
        {
            return "Durée hors limites.";
        }

        if (!Enum.IsDefined(snapshot.Status))
        {
            return "Statut inconnu.";
        }

        if (snapshot.MaybeHoursBefore is < RsvpRules.MinMaybeHours or > RsvpRules.MaxMaybeHours
            || !Enum.IsDefined(snapshot.MaybeAction))
        {
            return "Délai du « peut-être » invalide.";
        }

        if (snapshot.Location is { } location && location.Trim().Length > Match.MaxLocationLength)
        {
            return "Lieu trop long.";
        }

        if (snapshot.LinkedAccounts is { } linked && (linked.Count > MaxPlayers || linked.Contains(Guid.Empty)))
        {
            return "Comptes reliés invalides.";
        }

        if (snapshot.Players is null || snapshot.Players.Count > MaxPlayers)
        {
            return "Trop de joueurs.";
        }

        return snapshot.Players.Any(name => string.IsNullOrWhiteSpace(name) || name.Trim().Length > Player.MaxNameLength)
            ? "Nom de joueur vide ou trop long."
            : null;
    }

    /// <summary>La même copie avec les textes nettoyés.</summary>
    public static MatchSnapshot Clean(MatchSnapshot snapshot) => snapshot with
    {
        Location = string.IsNullOrWhiteSpace(snapshot.Location) ? null : snapshot.Location.Trim(),
        Players = snapshot.Players.Select(name => name.Trim()).ToList(),
        LinkedAccounts = snapshot.LinkedAccounts?.Distinct().ToList(),
    };
}
