using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AlFariq.Domain;

namespace AlFariq.Api.Tests;

public sealed class SyncEndpointTests : IClassFixture<SyncApiFactory>
{
    private readonly SyncApiFactory _factory;
    private readonly HttpClient _client;

    public SyncEndpointTests(SyncApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<HttpResponseMessage> PostAsync(string? token, SyncRequest? request = null)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/sync")
        {
            Content = JsonContent.Create(request ?? SyncSamples.Request("phone", 0)),
        };
        if (token is not null)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(message);
    }

    [Fact]
    public async Task A_request_without_a_token_is_refused()
    {
        // Act
        var response = await PostAsync(null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_valid_token_gives_access_and_the_data_belongs_to_its_subject()
    {
        // Arrange
        var user = Guid.NewGuid();
        var id = Guid.NewGuid();
        var request = SyncSamples.Request("phone", 0, SyncSamples.Change(id, SyncSamples.Now.AddHours(-1)));

        // Act
        var response = await PostAsync(SyncApiFactory.Token(user), request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<SyncResponse>();
        body!.Results.Should().ContainSingle().Which.Outcome.Should().Be(SyncOutcome.Applied);
        _factory.Store.Get(user, SyncStores.Players, id).Should().NotBeNull();
        _factory.Store.Get(Guid.NewGuid(), SyncStores.Players, id).Should().BeNull();
    }

    [Fact]
    public async Task A_token_signed_with_another_secret_is_refused()
    {
        // Act
        var response = await PostAsync(
            SyncApiFactory.Token(Guid.NewGuid(), secret: "another-secret-another-secret-another-secret"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        // Act
        var response = await PostAsync(SyncApiFactory.Token(Guid.NewGuid(), lifetime: TimeSpan.FromHours(-2)));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_from_another_project_is_refused()
    {
        // Act
        var response = await PostAsync(
            SyncApiFactory.Token(Guid.NewGuid(), issuer: "https://other.supabase.example/auth/v1"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_for_another_audience_is_refused()
    {
        // Act
        var response = await PostAsync(SyncApiFactory.Token(Guid.NewGuid(), audience: "anon"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_without_a_subject_is_refused()
    {
        // Act
        var response = await PostAsync(SyncApiFactory.Token(null));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_invalid_request_is_a_bad_request()
    {
        // Arrange
        var change = SyncSamples.Change(Guid.NewGuid(), SyncSamples.Now, store: "secrets");

        // Act
        var response = await PostAsync(
            SyncApiFactory.Token(Guid.NewGuid()), SyncSamples.Request("phone", 0, change));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
