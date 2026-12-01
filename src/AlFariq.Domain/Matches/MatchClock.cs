using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Où en est le chronomètre d'un match (US-019).</summary>
public enum ClockState
{
    /// <summary>Jamais lancé : c'est l'état de départ, le chrono ne démarre pas tout seul.</summary>
    NotStarted,

    Running,

    /// <summary>En pause (mi-temps, par exemple) : on peut le reprendre.</summary>
    Paused,

    /// <summary>Arrêté pour de bon ; on ne peut plus que le remettre à zéro.</summary>
    Stopped,
}

/// <summary>Une période pendant laquelle le chrono a tourné ; sans fin, il tourne encore.</summary>
public sealed record ClockRun(DateTimeOffset Start, DateTimeOffset? End = null);

/// <summary>
/// Le chronomètre d'un match (US-019). Rien ne compte les secondes : l'état se réduit aux heures de démarrage et de
/// pause, et le temps écoulé se calcule à l'affichage. Il reste donc juste si l'écran se verrouille, si l'appli passe
/// en arrière-plan ou est fermée, et il ne demande aucune connexion. Un chrono se remplace par un autre, il ne se
/// modifie pas.
/// </summary>
/// <param name="Runs">Les périodes de marche, de la plus ancienne à la plus récente.</param>
/// <param name="Stopped">Vrai une fois arrêté.</param>
public sealed record MatchClock(IReadOnlyList<ClockRun> Runs, bool Stopped = false)
{
    /// <summary>Le plus grand nombre de périodes (une par reprise) : garde-fou contre un fichier abîmé.</summary>
    public const int MaxRuns = 100;

    /// <summary>Un chrono jamais lancé.</summary>
    public static MatchClock Empty { get; } = new([]);

    [JsonIgnore]
    public ClockState State => Stopped ? ClockState.Stopped
        : Runs.Count == 0 ? ClockState.NotStarted
        : Last.End is null ? ClockState.Running
        : ClockState.Paused;

    private ClockRun Last => Runs[Runs.Count - 1];

    /// <summary>Le temps de jeu écoulé ; jamais négatif, même si l'heure de l'appareil a été reculée.</summary>
    public TimeSpan Elapsed(DateTimeOffset now) => Runs.Aggregate(
        TimeSpan.Zero,
        (total, run) => total + TimeSpan.FromTicks(Math.Max(0, ((run.End ?? now) - run.Start).Ticks)));

    /// <summary>La minute de jeu en cours : de 0 min 00 s à 0 min 59 s, c'est la minute 1.</summary>
    public int Minute(DateTimeOffset now) => (int)Elapsed(now).TotalMinutes + 1;

    /// <summary>Lance un chrono jamais lancé.</summary>
    /// <exception cref="InvalidOperationException">Le chrono n'est pas dans l'état de départ.</exception>
    public MatchClock Start(DateTimeOffset now) =>
        State == ClockState.NotStarted ? new MatchClock([new ClockRun(now)]) : throw Invalid("lancé");

    /// <summary>Met en pause un chrono qui tourne.</summary>
    public MatchClock Pause(DateTimeOffset now) =>
        State == ClockState.Running ? this with { Runs = Closed(now) } : throw Invalid("mis en pause");

    /// <summary>Reprend un chrono en pause.</summary>
    public MatchClock Resume(DateTimeOffset now) =>
        State == ClockState.Paused && Runs.Count < MaxRuns ? this with { Runs = [.. Runs, new ClockRun(now)] }
            : throw Invalid("repris");

    /// <summary>Arrête un chrono qui tourne ou qui est en pause.</summary>
    public MatchClock Stop(DateTimeOffset now) => State switch
    {
        ClockState.Running => this with { Runs = Closed(now), Stopped = true },
        ClockState.Paused => this with { Stopped = true },
        _ => throw Invalid("arrêté"),
    };

    /// <summary>
    /// Vrai si les périodes se suivent sans se chevaucher et si seule la dernière est ouverte : ce que produisent
    /// les commandes ci-dessus.
    /// </summary>
    public bool IsConsistent()
    {
        if (Runs is null || Runs.Count > MaxRuns)
        {
            return false;
        }

        for (var index = 0; index < Runs.Count; index++)
        {
            var run = Runs[index];
            var last = index == Runs.Count - 1;
            if ((run.End is null && !last)
                || (run.End is { } end && end < run.Start)
                || (index > 0 && Runs[index - 1].End is { } previous && run.Start < previous))
            {
                return false;
            }
        }

        // Un chrono arrêté n'a plus de période ouverte.
        return !(Stopped && Runs.Count > 0 && Last.End is null) && !(Stopped && Runs.Count == 0);
    }

    /// <summary>Les périodes, la dernière fermée à cette heure.</summary>
    private List<ClockRun> Closed(DateTimeOffset now) => [.. Runs.Take(Runs.Count - 1), Last with { End = now }];

    private static InvalidOperationException Invalid(string action) =>
        new($"Le chrono ne peut pas être {action} dans son état actuel.");
}
