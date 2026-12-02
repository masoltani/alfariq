using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Qui est composé dans un match (US-033), enregistré en texte.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MatchMode>))]
public enum MatchMode
{
    /// <summary>Deux équipes composées, A et B : le comportement d'origine.</summary>
    TwoTeams,

    /// <summary>Seule l'équipe A a des joueurs ; l'équipe B est un adversaire sans joueurs gérés.</summary>
    SingleTeam,
}

/// <summary>Les modes de match qu'un appareil propose à la création (réglage de « À propos », US-033).</summary>
public enum MatchModeChoice
{
    /// <summary>Les deux modes sont proposés.</summary>
    Both,

    /// <summary>Seulement « Deux équipes ».</summary>
    TwoTeams,

    /// <summary>Seulement « Mon équipe contre un adversaire ».</summary>
    SingleTeam,
}

/// <summary>Règles du choix des modes.</summary>
public static class MatchModes
{
    /// <summary>Le mode d'un nouveau match : celui qui est permis, « Deux équipes » si les deux le sont.</summary>
    public static MatchMode DefaultFor(MatchModeChoice choice) =>
        choice == MatchModeChoice.SingleTeam ? MatchMode.SingleTeam : MatchMode.TwoTeams;

    /// <summary>
    /// Les modes à proposer pour un match : ceux du réglage, plus le mode actuel d'un match existant, pour ne jamais
    /// l'obliger à en changer.
    /// </summary>
    public static IReadOnlyList<MatchMode> Offered(MatchModeChoice choice, MatchMode? current = null)
    {
        var modes = choice switch
        {
            MatchModeChoice.TwoTeams => new List<MatchMode> { MatchMode.TwoTeams },
            MatchModeChoice.SingleTeam => new List<MatchMode> { MatchMode.SingleTeam },
            _ => new List<MatchMode> { MatchMode.TwoTeams, MatchMode.SingleTeam },
        };

        if (current is { } existing && !modes.Contains(existing))
        {
            modes.Add(existing);
        }

        return modes;
    }

    /// <summary>Lit un réglage enregistré ; inconnu ou absent : les deux modes.</summary>
    public static MatchModeChoice ParseChoice(string? key) => key switch
    {
        "two" => MatchModeChoice.TwoTeams,
        "single" => MatchModeChoice.SingleTeam,
        _ => MatchModeChoice.Both,
    };

    public static string ToKey(MatchModeChoice choice) => choice switch
    {
        MatchModeChoice.TwoTeams => "two",
        MatchModeChoice.SingleTeam => "single",
        _ => "both",
    };
}
