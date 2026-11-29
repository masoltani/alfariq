using System.Globalization;

namespace AlFariq.Domain.Tests;

public class AppLanguageTests
{
    [Fact]
    public void The_three_languages_are_offered_with_French_first()
    {
        Assert.Equal(["fr", "en", "ar"], AppLanguage.All.Select(language => language.Code));
        Assert.Equal(AppLanguage.French, AppLanguage.Default);
    }

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("fr-FR", "fr")]
    [InlineData("en-GB", "en")]
    [InlineData("ar-EG", "ar")]
    [InlineData("AR", "ar")]
    [InlineData("de-DE", "fr")]
    [InlineData("", "fr")]
    [InlineData(null, "fr")]
    public void A_code_or_culture_name_gives_its_language_and_French_when_unknown(string? name, string expected) =>
        Assert.Equal(expected, AppLanguage.From(name).Code);

    [Fact]
    public void Only_Arabic_is_written_right_to_left()
    {
        Assert.Equal(["ltr", "ltr", "rtl"], AppLanguage.All.Select(language => language.Direction));
        Assert.True(AppLanguage.Arabic.IsRightToLeft);
    }

    [Fact]
    public void Language_names_are_written_in_their_own_language() =>
        Assert.Equal(["Français", "English", "العربية"], AppLanguage.All.Select(language => language.NativeName));

    [Fact]
    public void Every_culture_formats_dates_with_the_Gregorian_calendar()
    {
        var date = new DateTime(2026, 11, 28, 18, 30, 0);
        foreach (var language in AppLanguage.All)
        {
            var culture = language.CreateCulture();
            Assert.IsType<GregorianCalendar>(culture.DateTimeFormat.Calendar);
            Assert.Equal("2026-11-28", date.ToString("yyyy-MM-dd", culture));
        }
    }
}
