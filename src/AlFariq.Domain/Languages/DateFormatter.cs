using System.Globalization;

namespace AlFariq.Domain;

/// <summary>Le calendrier d'affichage des dates (US-018). Elles sont toujours enregistrées en grégorien.</summary>
public enum CalendarSystem
{
    Gregorian,

    /// <summary>Calendrier hijri civil Umm al-Qura.</summary>
    Hijri,
}

/// <summary>Ce qu'affiche une date.</summary>
public enum DatePattern
{
    /// <summary>« samedi 28 novembre 2026 ».</summary>
    WeekdayDayMonthYear,

    /// <summary>« samedi 28 novembre ».</summary>
    WeekdayDayMonth,

    /// <summary>« 28 novembre 2026 ».</summary>
    DayMonthYear,
}

/// <summary>
/// Met les dates en forme dans la langue d'affichage et le calendrier choisi (US-018). Le calendrier hijri est calculé
/// (Umm al-Qura) : le début d'un mois peut différer d'un jour de l'observation de la lune. Hors de ses bornes
/// (1900-2077), la date s'affiche en grégorien.
/// </summary>
public static class DateFormatter
{
    private static readonly UmAlQuraCalendar Hijri = new();

    private static readonly Dictionary<string, string[]> MonthNames = new()
    {
        ["fr"] =
        [
            "Mouharram", "Safar", "Rabi' al-awwal", "Rabi' ath-thani", "Joumada al-oula", "Joumada ath-thania",
            "Rajab", "Chaabane", "Ramadan", "Chawwal", "Dhou al-qi'da", "Dhou al-hijja",
        ],
        ["en"] =
        [
            "Muharram", "Safar", "Rabi' al-awwal", "Rabi' al-thani", "Jumada al-awwal", "Jumada al-thani",
            "Rajab", "Sha'ban", "Ramadan", "Shawwal", "Dhu al-Qi'dah", "Dhu al-Hijjah",
        ],
        ["ar"] =
        [
            "محرم", "صفر", "ربيع الأول", "ربيع الآخر", "جمادى الأولى", "جمادى الآخرة",
            "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة",
        ],
    };

    private static readonly Dictionary<string, string> Eras = new() { ["fr"] = "H", ["en"] = "AH", ["ar"] = "هـ" };

    /// <summary>Le calendrier choisi par l'utilisateur, fixé au démarrage de l'appli.</summary>
    public static CalendarSystem Calendar { get; set; } = CalendarSystem.Gregorian;

    public static string Format(DateTime date, DatePattern pattern) =>
        Format(date, pattern, CultureInfo.CurrentUICulture, Calendar);

    public static string Format(DateOnly date, DatePattern pattern) =>
        Format(date.ToDateTime(TimeOnly.MinValue), pattern, CultureInfo.CurrentUICulture, Calendar);

    public static string Format(DateTime date, DatePattern pattern, CultureInfo culture, CalendarSystem calendar)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (calendar == CalendarSystem.Hijri
            && date >= Hijri.MinSupportedDateTime
            && date <= Hijri.MaxSupportedDateTime)
        {
            var language = ChangelogLanguages.FromCulture(culture.Name);
            var day = Hijri.GetDayOfMonth(date).ToString(CultureInfo.InvariantCulture);
            var month = MonthNames[language][Hijri.GetMonth(date) - 1];
            var year = Hijri.GetYear(date).ToString(CultureInfo.InvariantCulture);
            var weekday = culture.DateTimeFormat.GetDayName(date.DayOfWeek);

            return pattern switch
            {
                DatePattern.WeekdayDayMonthYear => $"{weekday} {day} {month} {year} {Eras[language]}",
                DatePattern.WeekdayDayMonth => $"{weekday} {day} {month}",
                _ => $"{day} {month} {year} {Eras[language]}",
            };
        }

        return date.ToString(
            pattern switch
            {
                DatePattern.WeekdayDayMonthYear => "dddd d MMMM yyyy",
                DatePattern.WeekdayDayMonth => "dddd d MMMM",
                _ => "d MMMM yyyy",
            },
            culture);
    }

    /// <summary>Le calendrier d'une clé enregistrée (« hijri ») ; grégorien si elle est absente ou inconnue.</summary>
    public static CalendarSystem ParseCalendar(string? key) =>
        string.Equals(key, "hijri", StringComparison.OrdinalIgnoreCase)
            ? CalendarSystem.Hijri
            : CalendarSystem.Gregorian;

    public static string ToKey(CalendarSystem calendar) => calendar == CalendarSystem.Hijri ? "hijri" : "gregorian";
}
