using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-030 : la page publique d'un match, publiée par son organisateur et lue sans compte.</summary>
public sealed class PublicMatchTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 24, 19, 30, 0, TimeSpan.Zero);

    private readonly InMemoryInvitationStore _store = new();
    private readonly InvitationService _service;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _matchId = Guid.NewGuid();

    public PublicMatchTests() => _service = new InvitationService(_store, TimeProvider.System);

    private static PublicMatch Page(string location = "Stade Nord", MatchStatus status = MatchStatus.Finished) => new(
        Start,
        60,
        SportCatalog.FootballCode,
        5,
        location,
        status,
        new PublicTeam("Les Aigles", ["Karim", "Sami"], 3),
        new PublicTeam("Les Lions", ["Nabil"], 2));

    private static string TokenOf(string link) => link[(link.LastIndexOf('/') + 1)..];

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    [Fact]
    public async Task The_first_publication_gives_the_link_and_the_next_ones_keep_it()
    {
        // Arrange
        var first = await _service.PublishPublicMatchAsync(_owner, _matchId, Page(), LinkBase, false, CancellationToken.None);

        // Act
        var second = await _service.PublishPublicMatchAsync(_owner, _matchId, Page("Parc"), LinkBase, false, CancellationToken.None);
        var read = await _service.PublicMatchByTokenAsync(TokenOf(first.Link!), CancellationToken.None);

        // Assert
        first.Link.Should().StartWith($"{LinkBase}/m/");
        second.Link.Should().BeNull();
        read!.Value.Page.Location.Should().Be("Parc");
    }

    [Fact]
    public async Task A_new_link_makes_the_old_one_stop_working()
    {
        // Arrange
        var first = await _service.PublishPublicMatchAsync(_owner, _matchId, Page(), LinkBase, false, CancellationToken.None);

        // Act
        var renewed = await _service.PublishPublicMatchAsync(_owner, _matchId, Page(), LinkBase, true, CancellationToken.None);

        // Assert
        renewed.Link.Should().NotBeNull();
        renewed.Link.Should().NotBe(first.Link);
        (await _service.PublicMatchByTokenAsync(TokenOf(first.Link!), CancellationToken.None)).Should().BeNull();
        (await _service.PublicMatchByTokenAsync(TokenOf(renewed.Link!), CancellationToken.None)).Should().NotBeNull();
    }

    [Fact]
    public async Task Turning_the_page_off_removes_it_and_says_so_once()
    {
        // Arrange
        var published = await _service.PublishPublicMatchAsync(_owner, _matchId, Page(), LinkBase, false, CancellationToken.None);

        // Act
        var stopped = await _service.StopPublicMatchAsync(_owner, _matchId, CancellationToken.None);
        var again = await _service.StopPublicMatchAsync(_owner, _matchId, CancellationToken.None);

        // Assert
        stopped.Should().BeTrue();
        again.Should().BeFalse();
        (await _service.PublicMatchByTokenAsync(TokenOf(published.Link!), CancellationToken.None)).Should().BeNull();
        (await _service.PublicMatchStatusAsync(_owner, _matchId, CancellationToken.None)).Active.Should().BeFalse();
    }

    [Fact]
    public async Task Only_the_owner_sees_the_status_and_can_turn_off_a_page()
    {
        // Arrange
        await _service.PublishPublicMatchAsync(_owner, _matchId, Page(), LinkBase, false, CancellationToken.None);
        var stranger = Guid.NewGuid();

        // Act
        var status = await _service.PublicMatchStatusAsync(stranger, _matchId, CancellationToken.None);
        var stopped = await _service.StopPublicMatchAsync(stranger, _matchId, CancellationToken.None);

        // Assert
        status.Active.Should().BeFalse();
        stopped.Should().BeFalse();
    }

    [Fact]
    public async Task An_invalid_page_is_refused()
    {
        // Arrange
        var page = Page() with { SportCode = "inconnu" };

        // Act
        var code = await CodeOfAsync(() => _service.PublishPublicMatchAsync(_owner, _matchId, page, LinkBase, false, CancellationToken.None));

        // Assert
        code.Should().Be("invalid");
    }

    [Fact]
    public async Task A_token_that_does_not_look_like_one_is_unknown()
    {
        // Act
        var read = await _service.PublicMatchByTokenAsync("pas-un-jeton", CancellationToken.None);

        // Assert
        read.Should().BeNull();
    }

    [Fact]
    public void The_page_shows_the_score_the_lineup_and_the_open_graph_tags()
    {
        // Act
        var html = PublicMatchHtml.Render(Page(), Start, $"{LinkBase}/m/abc", "https://app.example.test", "fr");

        // Assert
        html.Should().Contain("<meta property=\"og:title\" content=\"Les Aigles 3 – 2 Les Lions\">");
        html.Should().Contain("2026-12-24 19:30 UTC");
        html.Should().Contain("<p class=\"score\">3 – 2</p>");
        html.Should().Contain("<li>Karim</li>").And.Contain("<li>Nabil</li>");
        html.Should().Contain($"<meta property=\"og:url\" content=\"{LinkBase}/m/abc\">");
        html.Should().NotContain("<script");
    }

    [Fact]
    public void A_match_not_played_yet_shows_no_score()
    {
        // Arrange
        var page = Page(status: MatchStatus.Planned) with { TeamA = new PublicTeam("Les Aigles", [], null) };

        // Act
        var html = PublicMatchHtml.Render(page, Start, $"{LinkBase}/m/abc", "#", "en");

        // Assert
        html.Should().NotContain("class=\"score\"");
        html.Should().Contain("No players yet");
        html.Should().Contain("<title>Les Aigles – Les Lions</title>");
    }

    [Fact]
    public void Everything_that_comes_from_a_user_is_escaped()
    {
        // Arrange
        var page = Page("<img src=x onerror=alert(1)>") with
        {
            TeamA = new PublicTeam("\"><script>x</script>", ["<b>Karim</b>"], 1),
        };

        // Act
        var html = PublicMatchHtml.Render(page, Start, $"{LinkBase}/m/abc", "#", "fr");

        // Assert
        html.Should().NotContain("<script>").And.NotContain("<img").And.NotContain("<b>Karim");
        html.Should().Contain("&lt;b&gt;Karim&lt;/b&gt;");
    }
}
