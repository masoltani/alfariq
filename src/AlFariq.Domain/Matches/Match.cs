using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>État enregistré d'un match, en texte (« En cours » se déduit de l'heure, il n'est pas saisi).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MatchStatus>))]
public enum MatchStatus
{
    Planned,

    /// <summary>Un score est validé (US-012).</summary>
    Finished,

    Cancelled,
}

/// <summary>Une rencontre (US-006).</summary>
public sealed class Match : Entity
{
    public const int MinPlayersPerSide = 1;
    public const int MaxPlayersPerSide = 30;
    public const int MinDurationMinutes = 10;
    public const int MaxDurationMinutes = 300;
    public const int DefaultDurationMinutes = 60;
    public const int MaxLocationLength = 100;
    public const int MaxNotesLength = 500;
    public const int MaxCancellationReasonLength = 200;
    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    /// <summary>Début, avec le décalage UTC du lieu de saisie.</summary>
    public DateTimeOffset StartsAt { get; set; }

    public int DurationMinutes { get; set; } = DefaultDurationMinutes;

    /// <summary>Code de <see cref="SportCatalog"/>.</summary>
    public string SportCode { get; set; } = SportCatalog.FootballCode;

    /// <summary>Format : nombre de joueurs par équipe.</summary>
    public int PlayersPerSide { get; set; }

    public string? Location { get; set; }

    /// <summary>
    /// Mon équipe (US-034) ; null pour un match sans équipe. Le nom et la couleur du côté A sont ceux du moment du
    /// match (<see cref="MatchSide"/>), pas ceux de l'équipe aujourd'hui.
    /// </summary>
    public Guid? TeamId { get; set; }

    public string? Notes { get; set; }

    public MatchStatus Status { get; set; } = MatchStatus.Planned;

    /// <summary>Motif facultatif d'un match annulé ; null dans les autres états.</summary>
    public string? CancellationReason { get; set; }

    /// <summary>
    /// Deux équipes composées (par défaut, y compris pour les matchs enregistrés avant US-033) ou une seule face à un
    /// adversaire sans joueurs.
    /// </summary>
    public MatchMode Mode { get; set; } = MatchMode.TwoTeams;

    /// <summary>
    /// US-027 : combien d'heures avant le match un invité qui a répondu « peut-être » doit confirmer ou se retirer.
    /// </summary>
    public int MaybeHoursBefore { get; set; } = RsvpRules.DefaultMaybeHours;

    /// <summary>US-027 : ce qui se passe quand ce délai approche (rappeler, retirer, ne rien faire).</summary>
    public MaybeAction MaybeAction { get; set; } = MaybeAction.Remind;

    /// <summary>US-027 : vrai si les invités voient qui a répondu quoi ; sinon seul l'organisateur le voit.</summary>
    public bool ShowAnswers { get; set; }

    /// <summary>
    /// Vrai (par défaut) : quand une place se libère, le premier de la liste d'attente la prend tout seul (US-029) ;
    /// faux : l'organisateur le décide.
    /// </summary>
    public bool AutoPromote { get; set; } = true;

    /// <summary>Le chronomètre (US-019), jamais lancé tant que l'organisateur ne le décide pas.</summary>
    public MatchClock Clock { get; set; } = MatchClock.Empty;

    /// <summary>Vrai pour un match d'une seule équipe face à un adversaire sans joueurs (US-033).</summary>
    [JsonIgnore]
    public bool IsSingleTeam => Mode == MatchMode.SingleTeam;

    /// <summary>Nombre de joueurs attendus : les deux équipes au format du match, ou une seule (US-033).</summary>
    [JsonIgnore]
    public int ExpectedPlayers => (IsSingleTeam ? 1 : 2) * PlayersPerSide;

    [JsonIgnore]
    public DateTimeOffset EndsAt => StartsAt.AddMinutes(DurationMinutes);

    /// <summary>Vrai une fois l'heure de fin atteinte.</summary>
    public bool IsOver(DateTimeOffset now) => EndsAt <= now;

    /// <summary>
    /// Un match passé : terminé (même si le score est saisi avant la fin prévue) ou à l'heure de fin dépassée. Un
    /// match en cours n'est pas encore passé.
    /// </summary>
    public bool IsPast(DateTimeOffset now) => Status == MatchStatus.Finished || IsOver(now);
}
