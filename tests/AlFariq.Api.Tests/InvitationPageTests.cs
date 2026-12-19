using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-026 : la page d'aperçu lue par les messageries.</summary>
public class InvitationPageTests
{
    private const string AppLink = "https://app.example.test/alfariq/invitation/abc";
    private const string PageLink = "https://api.example.test/i/abc";

    private static InvitationPreview Match(
        string title = "Jeudi soir",
        InvitationStatus status = InvitationStatus.Active,
        string? location = "Stade Nord") => new(
            InvitationTarget.Match,
            title,
            new DateTimeOffset(2026, 12, 24, 19, 30, 0, TimeSpan.Zero),
            location,
            4,
            new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero),
            status);

    [Fact]
    public void The_page_carries_the_open_graph_title_date_place_and_places()
    {
        // Arrange
        var preview = Match();

        // Act
        var html = InvitationPage.Render(preview, AppLink, PageLink, "fr");

        // Assert
        html.Should().Contain("<meta property=\"og:title\" content=\"Invitation à un match : Jeudi soir\">");
        html.Should().Contain("2026-12-24 19:30 UTC");
        html.Should().Contain("Stade Nord");
        html.Should().Contain("4 places restantes");
        html.Should().Contain($"<meta property=\"og:url\" content=\"{PageLink}\">");
        html.Should().Contain($"<meta http-equiv=\"refresh\" content=\"0;url={AppLink}\">");
    }

    [Fact]
    public void What_an_organizer_typed_is_escaped()
    {
        // Arrange
        var preview = Match(title: "<script>alert(1)</script>\"onload=\"x", location: "<b>Stade</b> & Cie");

        // Act
        var html = InvitationPage.Render(preview, AppLink, PageLink, "fr");

        // Assert
        html.Should().NotContain("<script>");
        html.Should().NotContain("<b>Stade</b>");
        html.Should().Contain("&lt;script&gt;");
        html.Should().Contain("&amp; Cie");
    }

    [Theory]
    [InlineData(InvitationStatus.Revoked, "L'organisateur a révoqué ce lien")]
    [InlineData(InvitationStatus.Expired, "Ce lien a expiré")]
    [InlineData(InvitationStatus.Full, "Plus de places")]
    public void A_link_that_no_longer_works_says_so_instead_of_the_places(InvitationStatus status, string text)
    {
        // Arrange
        var preview = Match(status: status);

        // Act
        var html = InvitationPage.Render(preview, AppLink, PageLink, "fr");

        // Assert
        html.Should().Contain(text.Replace("'", "&#39;"));
        html.Should().NotContain("places restantes");
    }

    [Theory]
    [InlineData("ar-TN,ar;q=0.9,fr;q=0.8", "ar", "rtl")]
    [InlineData("en-US,en;q=0.9", "en", "ltr")]
    [InlineData("fr-FR", "fr", "ltr")]
    [InlineData("de-DE", "fr", "ltr")]
    [InlineData(null, "fr", "ltr")]
    public void The_page_follows_the_reader_language_and_direction(string? header, string language, string direction)
    {
        // Arrange
        var chosen = InvitationPage.LanguageOf(header);

        // Act
        var html = InvitationPage.Render(Match(), AppLink, PageLink, chosen);

        // Assert
        chosen.Should().Be(language);
        html.Should().Contain($"<html lang=\"{language}\" dir=\"{direction}\">");
    }

    [Fact]
    public void The_page_keeps_search_engines_and_referrers_away_and_an_unknown_link_reveals_nothing()
    {
        // Arrange
        var known = InvitationPage.Render(Match(), AppLink, PageLink, "en");

        // Act
        var unknown = InvitationPage.RenderUnknown(AppLink, "en");

        // Assert
        known.Should().Contain("noindex");
        known.Should().Contain("name=\"referrer\" content=\"no-referrer\"");
        unknown.Should().Contain("Unknown link");
        unknown.Should().NotContain("og:title");
        unknown.Should().NotContain("Jeudi");
    }
}
