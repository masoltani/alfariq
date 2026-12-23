using System.Net;
using System.Text.Json;
using AlFariq.Application;
using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-032 : « mes données » en un fichier (serveur + appareil) et la suppression du compte côté appli.</summary>
public sealed class AccountDataServiceTests : IDisposable
{
    private readonly Fixture _fixture = new();
    private readonly StubHttpHandler _server = new();
    private readonly FakeAccount _account = new();
    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    public void Dispose() => _app.Dispose();

    private InvitationClient Client() =>
        new(new HttpClient(_server), new SyncOptions { ApiUrl = "https://api.example.test" }, _account);

    private AccountDataService Service() =>
        new(Client(), _app.GetRequiredService<BackupService>(), new FakeClock());

    [Fact]
    public async Task The_export_holds_what_the_server_keeps_and_the_device_backup()
    {
        // Arrange
        var accountId = _fixture.Create<Guid>();
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, $"{{\"accountId\":\"{accountId}\",\"invitations\":[]}}");

        // Act
        var file = await Service().BuildExportAsync();
        using var document = JsonDocument.Parse(file.Content);

        // Assert
        file.ServerIncluded.Should().BeTrue();
        file.FileName.Should().Be("alfariq-mes-donnees-2026-11-25.json");
        document.RootElement.GetProperty("serverIncluded").GetBoolean().Should().BeTrue();
        document.RootElement.GetProperty("server").GetProperty("accountId").GetGuid().Should().Be(accountId);
        document.RootElement.GetProperty("device").GetProperty("application").GetString().Should().Be(AppInfo.Name);
        _server.Requests.Should().ContainSingle().Subject.Uri.AbsoluteUri.Should().Be("https://api.example.test/account/export");
    }

    [Fact]
    public async Task Without_a_network_the_export_still_gives_the_device_data_and_says_so()
    {
        // Arrange
        _server.Fail();

        // Act
        var file = await Service().BuildExportAsync();
        using var document = JsonDocument.Parse(file.Content);

        // Assert
        file.ServerIncluded.Should().BeFalse();
        document.RootElement.GetProperty("serverIncluded").GetBoolean().Should().BeFalse();
        document.RootElement.GetProperty("server").ValueKind.Should().Be(JsonValueKind.Null);
        document.RootElement.GetProperty("device").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task Deleting_posts_the_confirmation_and_gives_back_the_summary()
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new AccountDeleted(1, 2, 3), new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        // Act
        var result = await Client().DeleteAccountAsync();

        // Assert
        result.Value.Should().Be(new AccountDeleted(1, 2, 3));
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.Uri.AbsoluteUri.Should().Be("https://api.example.test/account/delete");
        sent.Body.Should().Contain("\"confirm\":true");
    }

    [Fact]
    public async Task A_too_old_sign_in_is_reported_as_such()
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.Forbidden, JsonSerializer.Serialize(new Dictionary<string, object?> { ["status"] = 403, ["code"] = "reauth_required" }));

        // Act
        var result = await Client().DeleteAccountAsync();

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.ReauthRequired);
    }
}
