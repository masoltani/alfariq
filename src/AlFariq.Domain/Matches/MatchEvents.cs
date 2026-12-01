namespace AlFariq.Domain;

/// <summary>Ce qui paraît incohérent dans les événements d'un match (US-019). Jamais bloquant.</summary>
public enum EventWarningKind
{
    /// <summary>Deuxième carton jaune sans carton rouge : un rouge est probablement à noter.</summary>
    SecondYellow,

    /// <summary>Événement d'un joueur après son carton rouge.</summary>
    AfterRedCard,

    /// <summary>Minute au-delà de la durée prévue du match.</summary>
    BeyondDuration,
}

/// <summary>Un événement à signaler à l'organisateur.</summary>
public sealed record EventWarning(Guid EventId, EventWarningKind Kind);

/// <summary>Règles communes aux événements d'un match (US-019).</summary>
public static class MatchEvents
{
    /// <summary>Temps additionnel toléré au-delà de la durée prévue, en minutes.</summary>
    public const int AdditionalMinutes = 30;

    /// <summary>La plus grande minute acceptée : la durée du match et son temps additionnel.</summary>
    public static int MaxMinute(Match match)
    {
        ArgumentNullException.ThrowIfNull(match);
        return match.DurationMinutes + AdditionalMinutes;
    }

    /// <summary>Vrai si la minute est absente ou comprise entre 1 et <see cref="MaxMinute"/>.</summary>
    public static bool IsValidMinute(Match match, int? minute) =>
        minute is null || (minute >= 1 && minute <= MaxMinute(match));

    /// <summary>
    /// La minute à proposer pour un nouvel événement : celle du chrono tant qu'il tourne, sinon rien. Elle ne dépasse
    /// pas la dernière minute acceptée.
    /// </summary>
    public static int? SuggestedMinute(Match match, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        return match.Clock.State == ClockState.Running ? Math.Min(match.Clock.Minute(now), MaxMinute(match)) : null;
    }

    public static bool IsCard(MatchEventType type) => type is MatchEventType.YellowCard or MatchEventType.RedCard;

    /// <summary>Du plus tôt au plus tard ; ceux sans minute viennent ensuite, dans l'ordre de saisie.</summary>
    public static IReadOnlyList<MatchEvent> Chronological(IEnumerable<MatchEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        return events
            .OrderBy(item => item.Minute is null)
            .ThenBy(item => item.Minute)
            .ThenBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .ToList();
    }

    /// <summary>Les incohérences à signaler, par événement.</summary>
    public static IReadOnlyList<EventWarning> Warnings(Match match, IEnumerable<MatchEvent> events)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(events);

        var ordered = Chronological(events);
        var warnings = new List<EventWarning>();

        foreach (var item in ordered)
        {
            if (item.Minute > match.DurationMinutes)
            {
                warnings.Add(new EventWarning(item.Id, EventWarningKind.BeyondDuration));
            }
        }

        foreach (var player in ordered.GroupBy(item => item.PlayerId))
        {
            var items = player.ToList();
            var red = items.FirstOrDefault(item => item.Type == MatchEventType.RedCard);

            var yellows = items.Where(item => item.Type == MatchEventType.YellowCard).ToList();
            if (yellows.Count >= 2 && red is null)
            {
                warnings.Add(new EventWarning(yellows[1].Id, EventWarningKind.SecondYellow));
            }

            if (red?.Minute is { } redMinute)
            {
                warnings.AddRange(items
                    .Where(item => item.Id != red.Id && item.Minute > redMinute)
                    .Select(item => new EventWarning(item.Id, EventWarningKind.AfterRedCard)));
            }
        }

        return warnings;
    }
}
