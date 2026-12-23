using System.Net;
using System.Net.Http.Json;
using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-032 : les points d'entrée du compte ne répondent qu'à une personne connectée.</summary>
public sealed class AccountEndpointTests : IClassFixture<SyncApiFactory>
{
    private readonly HttpClient _client;

    public AccountEndpointTests(SyncApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Exporting_and_deleting_need_a_sign_in()
    {
        // Act
        using var export = await _client.GetAsync("/account/export");
        using var delete = await _client.PostAsJsonAsync("/account/delete", new DeleteAccountRequest(true));

        // Assert
        export.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        delete.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
