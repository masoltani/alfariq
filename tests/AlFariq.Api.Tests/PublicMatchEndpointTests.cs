using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-030 : la page publique d'un match de bout en bout (publication, lecture sans compte, désactivation).</summary>
public sealed class PublicMatchEndpointTests : IClassFixture<SyncApiFactory>
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 19, 30, 0, TimeSpan.Zero);

    private readonly HttpClient _client;

    public PublicMatchEndpointTests(SyncApiFactory factory) => _client = factory.CreateClient();

    private static PublicMatch Page() => new(
        Start,
        60,
        SportCatalog.FootballCode,
        5,
        "Stade Nord",
        MatchStatus.Finished,
        new PublicTeam("Les Aigles", ["Karim", "Sami"], 3),
        new PublicTeam("Les Lions", ["Nabil"], 2));

    private static string TokenOf(string link) => link[(link.LastIndexOf('/') + 1)..];

    [Fact]
    public async Task The_public_page_is_published_read_without_an_account_and_turned_off_end_to_end()
    {
        // Arrange
        var user = Guid.NewGuid();
        var match = Guid.NewGuid();
        HttpRequestMessage Put(string url, HttpMethod method, object? body = null)
        {
            var message = new HttpRequestMessage(method, url);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SyncApiFactory.Token(user));
            if (body is not null)
            {
                message.Content = JsonContent.Create(body);
            }

            return message;
        }

        using var publish = await _client.SendAsync(Put($"/public/match/{match}", HttpMethod.Put, Page()));
        var published = (await publish.Content.ReadFromJsonAsync<PublicMatchPublished>())!;
        var token = TokenOf(published.Link!);

        // Act
        using var anonymous = await _client.GetAsync($"/m/{token}");
        using var off = await _client.SendAsync(Put($"/public/match/{match}", HttpMethod.Delete));
        using var after = await _client.GetAsync($"/m/{token}");
        using var withoutAccount = await _client.PutAsJsonAsync($"/public/match/{match}", Page());

        // Assert
        publish.StatusCode.Should().Be(HttpStatusCode.OK);
        published.Link.Should().StartWith($"{SyncApiFactory.InvitationPublicUrl}/m/");
        anonymous.StatusCode.Should().Be(HttpStatusCode.OK);
        (await anonymous.Content.ReadAsStringAsync()).Should().Contain("Les Aigles 3 – 2 Les Lions");
        anonymous.Headers.CacheControl!.NoStore.Should().BeTrue();
        off.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
        withoutAccount.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
