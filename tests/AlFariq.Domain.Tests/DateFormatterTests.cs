using System.Globalization;

namespace AlFariq.Domain.Tests;

public class DateFormatterTests
{
    private static readonly DateTime Saturday = new(2026, 11, 28, 18, 30, 0);

    [Theory]
    [InlineData("fr-FR", DatePattern.WeekdayDayMonthYear, "samedi 28 novembre 2026")]
    [InlineData("fr-FR", DatePattern.WeekdayDayMonth, "samedi 28 novembre")]
    [InlineData("fr-FR", DatePattern.DayMonthYear, "28 novembre 2026")]
    [InlineData("en-GB", DatePattern.WeekdayDayMonthYear, "Saturday 28 November 2026")]
    public void Gregorian_dates_follow_the_display_culture(string cultureName, DatePattern pattern, string expected) =>
        Assert.Equal(
            expected,
            DateFormatter.Format(Saturday, pattern, CultureInfo.GetCultureInfo(cultureName), CalendarSystem.Gregorian));

    [Theory]
    [InlineData("fr-FR", " H")]
    [InlineData("en-GB", " AH")]
    [InlineData("ar", " هـ")]
    public void Hijri_dates_name_their_calendar_with_the_year(string cultureName, string era)
    {
        var text = DateFormatter.Format(
            Saturday, DatePattern.DayMonthYear, CultureInfo.GetCultureInfo(cultureName), CalendarSystem.Hijri);

        Assert.EndsWith(era, text);
        Assert.Contains("1448", text); // novembre 2026 tombe dans l'année hijri 1448
        Assert.DoesNotContain("2026", text);
    }

    [Fact]
    public void A_hijri_date_without_year_has_no_year_or_era()
    {
        var text = DateFormatter.Format(
            Saturday, DatePattern.WeekdayDayMonth, CultureInfo.GetCultureInfo("fr-FR"), CalendarSystem.Hijri);

        Assert.StartsWith("samedi ", text);
        Assert.DoesNotContain("1448", text);
        Assert.DoesNotContain("2026", text);
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-GB")]
    [InlineData("ar")]
    public void Hijri_days_follow_each_other_over_two_years(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        int? previous = null;
        var months = new HashSet<string>();
        for (var date = new DateTime(2026, 1, 1); date < new DateTime(2028, 1, 1); date = date.AddDays(1))
        {
            var parts = DateFormatter.Format(date, DatePattern.DayMonthYear, culture, CalendarSystem.Hijri).Split(' ');
            var day = int.Parse(parts[0], CultureInfo.InvariantCulture);

            Assert.InRange(day, 1, 30);
            Assert.True(
                previous is null || day == previous + 1 || day == 1,
                $"{date:yyyy-MM-dd} : {day} après {previous}.");
            previous = day;
            months.Add(string.Join(' ', parts[1..^2]));
        }

        // 24 mois grégoriens couvrent les douze mois hijri, chacun avec un nom distinct.
        Assert.Equal(12, months.Count);
    }

    [Fact]
    public void A_date_outside_the_hijri_calendar_range_falls_back_to_Gregorian()
    {
        var date = new DateTime(2100, 6, 1);
        var culture = CultureInfo.GetCultureInfo("fr-FR");

        Assert.Equal(
            DateFormatter.Format(date, DatePattern.DayMonthYear, culture, CalendarSystem.Gregorian),
            DateFormatter.Format(date, DatePattern.DayMonthYear, culture, CalendarSystem.Hijri));
    }

    [Theory]
    [InlineData("hijri", CalendarSystem.Hijri)]
    [InlineData("HIJRI", CalendarSystem.Hijri)]
    [InlineData("gregorian", CalendarSystem.Gregorian)]
    [InlineData("", CalendarSystem.Gregorian)]
    [InlineData(null, CalendarSystem.Gregorian)]
    [InlineData("lunaire", CalendarSystem.Gregorian)]
    public void A_stored_key_gives_its_calendar_and_Gregorian_when_unknown(string? key, CalendarSystem expected) =>
        Assert.Equal(expected, DateFormatter.ParseCalendar(key));

    [Fact]
    public void Calendar_keys_round_trip()
    {
        foreach (var calendar in Enum.GetValues<CalendarSystem>())
        {
            Assert.Equal(calendar, DateFormatter.ParseCalendar(DateFormatter.ToKey(calendar)));
        }
    }
}
