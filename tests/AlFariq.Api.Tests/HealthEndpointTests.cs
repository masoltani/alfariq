using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Api.Tests;

public class HealthEndpointTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(ApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Health_answers_200_with_version_and_commit_without_needing_the_database()
    {
        // Arrange
        // Act
        var response = await _client.GetAsync("/health");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("status").GetString().Should().Be("Healthy");
        body.GetProperty("name").GetString().Should().Be(AppInfo.Name);
        body.GetProperty("version").GetString().Should().Be(AppInfo.Version);
        body.GetProperty("commit").GetString().Should().Be("abc123def");
    }

    [Fact]
    public async Task Ready_answers_503_when_no_database_is_configured()
    {
        // Arrange
        // Act
        var response = await _client.GetAsync("/health/ready");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("status").GetString().Should().Be("Unhealthy");
        body.GetProperty("checks").GetProperty("database").GetProperty("status").GetString().Should().Be("Unhealthy");
    }

    [Fact]
    public async Task Unknown_route_answers_a_problem_details_body_with_a_trace_id()
    {
        // Arrange
        // Act
        var response = await _client.GetAsync("/does-not-exist");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        body.GetProperty("status").GetInt32().Should().Be(404);
        body.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }
}
