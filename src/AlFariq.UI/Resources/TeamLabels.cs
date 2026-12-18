using AlFariq.Application;
using AlFariq.Domain;
using Microsoft.Extensions.Localization;

namespace AlFariq.UI.Resources;

/// <summary>Noms affichés des équipes et clés de traduction des couleurs.</summary>
public static class TeamLabels
{
    public static string ColorKey(string colorCode) => $"Color_{colorCode}";

    public static string RoleKey(TeamRole role) => $"TeamRole_{role}";

    /// <summary>Le nom choisi, sinon « Équipe A » ou « Équipe B ».</summary>
    public static string Name(IStringLocalizer localizer, TeamSide side, string? customName)
    {
        if (!string.IsNullOrWhiteSpace(customName))
        {
            return customName;
        }

        return localizer[side == TeamSide.A ? "Teams_DefaultA" : "Teams_DefaultB"].Value;
    }

    /// <summary>Le nom d'une équipe d'un match : celui choisi, sinon « Équipe A / B » ou « Adversaire ».</summary>
    public static string Name(IStringLocalizer localizer, TeamLineup team)
    {
        ArgumentNullException.ThrowIfNull(team);

        return team.IsOpponent && string.IsNullOrWhiteSpace(team.Name)
            ? localizer["Teams_DefaultOpponent"].Value
            : Name(localizer, team.Side, team.Name);
    }
}
