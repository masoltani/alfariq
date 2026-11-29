using System.Globalization;
using AlFariq.Domain;

namespace AlFariq.UI.Resources;

/// <summary>Mise en forme des dates de match dans la langue d'affichage, et clés de traduction des statuts.</summary>
public static class MatchLabels
{
    public static string LongDate(DateTime local) => DateFormatter.Format(local, DatePattern.WeekdayDayMonthYear);

    public static string StatusKey(MatchStatus status) => $"Match_Status{status}";

    public static string Time(DateTime local) => local.ToString("HH:mm", CultureInfo.CurrentUICulture);
}
