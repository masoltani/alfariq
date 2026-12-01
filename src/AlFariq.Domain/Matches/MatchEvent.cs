using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Nature d'un événement de match, stockée en texte.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MatchEventType>))]
public enum MatchEventType
{
    Goal,
    Assist,

    /// <summary>Carton jaune (US-019).</summary>
    YellowCard,

    /// <summary>Carton rouge (US-019).</summary>
    RedCard,

    /// <summary>But marqué contre son propre camp (US-019) : il compte pour l'équipe adverse.</summary>
    OwnGoal,

    /// <summary>Remplacement (US-019) : le joueur sort, <see cref="MatchEvent.ReplacementPlayerId"/> entre.</summary>
    Substitution,
}

/// <summary>
/// Un événement de match (US-012, US-019, RG-RES-02), facultatif : but, passe décisive, but contre son camp, carton,
/// remplacement.
/// Le participant est désigné par le couple match et joueur : ses événements le suivent s'il change d'équipe, ou
/// s'il est retiré du match puis réinscrit.
/// </summary>
public sealed class MatchEvent : Entity
{
    public Guid MatchId { get; set; }

    public Guid PlayerId { get; set; }

    public MatchEventType Type { get; set; }

    /// <summary>Pour un remplacement, le joueur entrant (de la même équipe) ; null pour tout autre événement.</summary>
    public Guid? ReplacementPlayerId { get; set; }

    /// <summary>Minute de jeu (de 1 à <see cref="MatchEvents.MaxMinute"/>), si elle est connue.</summary>
    public int? Minute { get; set; }
}
