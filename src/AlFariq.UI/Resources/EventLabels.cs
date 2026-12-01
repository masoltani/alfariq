using AlFariq.Domain;

namespace AlFariq.UI.Resources;

/// <summary>Symboles et clés de traduction des événements d'un match (US-019).</summary>
public static class EventLabels
{
    /// <summary>L'ordre de présentation dans le formulaire.</summary>
    public static IReadOnlyList<MatchEventType> All { get; } =
    [
        MatchEventType.Goal,
        MatchEventType.Assist,
        MatchEventType.OwnGoal,
        MatchEventType.YellowCard,
        MatchEventType.RedCard,
        MatchEventType.Substitution,
    ];

    /// <summary>Un symbole décoratif : le texte du type reste toujours affiché à côté.</summary>
    public static string Symbol(MatchEventType type) => type switch
    {
        MatchEventType.Goal => "⚽",
        MatchEventType.Assist => "👟",
        MatchEventType.OwnGoal => "🥅",
        MatchEventType.YellowCard => "🟨",
        MatchEventType.RedCard => "🟥",
        MatchEventType.Substitution => "🔁",
        _ => "•",
    };

    public static string Key(MatchEventType type) => $"Event_{type}";
}
