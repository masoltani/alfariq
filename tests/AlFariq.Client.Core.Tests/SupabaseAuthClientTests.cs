using System.Net;
using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Client.Core.Auth;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public class SupabaseAuthClientTests
{
    private const string Url = "https://abc.supabase.co";
    private const string Key = "sb_publishable_test";

    private readonly StubHttpHandler _handler = new();
    private readonly FakeClock _clock = new();

    private SupabaseAuthClient CreateClient(AuthOptions? options = null) =>
        new(new HttpClient(_handler), options ?? new AuthOptions { SupabaseUrl = Url, PublishableKey = Key }, _clock);

    [Fact]
    public async Task SignInWithPassword_posts_the_credentials_with_the_public_key()
    {
        // Arrange
        var expiresAt = _clock.GetUtcNow().AddHours(1);
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, StubHttpHandler.SessionJson("access-1", "refresh-1", expiresAt, "ali@example.com"));
        var client = CreateClient();

        // Act
        var call = await client.SignInWithPasswordAsync("ali@example.com", "motdepasse1");

        // Assert
        var request = _handler.Requests.Should().ContainSingle().Subject;
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/token?grant_type=password");
        request.ApiKey.Should().Be(Key);
        request.Bearer.Should().BeNull();
        using var body = JsonDocument.Parse(request.Body!);
        body.RootElement.GetProperty("email").GetString().Should().Be("ali@example.com");
        body.RootElement.GetProperty("password").GetString().Should().Be("motdepasse1");
        call.Session.Should().Be(new AuthSession(
            "access-1", "refresh-1", DateTimeOffset.FromUnixTimeSeconds(expiresAt.ToUnixTimeSeconds()),
            "user-1", "ali@example.com"));
    }

    [Fact]
    public async Task A_session_without_expires_at_expires_after_expires_in_seconds()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK,
            """{"access_token":"a","refresh_token":"r","expires_in":600,"user":{"id":"u","email":"x@y.fr"}}""");

        // Act
        var call = await CreateClient().SignInWithPasswordAsync("x@y.fr", "motdepasse1");

        // Assert
        call.Session!.ExpiresAt.Should().Be(_clock.GetUtcNow().AddSeconds(600));
    }

    [Fact]
    public async Task SignUp_without_a_session_in_the_answer_means_a_code_was_sent()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, """{"id":"u1","email":"a@b.fr"}""");

        // Act
        var call = await CreateClient().SignUpAsync("a@b.fr", "motdepasse1");

        // Assert
        call.Succeeded.Should().BeTrue();
        call.Session.Should().BeNull();
        _handler.Requests.Single().Uri.ToString().Should().Be($"{Url}/auth/v1/signup");
    }

    [Fact]
    public async Task SendCode_does_not_create_accounts()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.SendCodeAsync("a@b.fr");

        // Assert
        var request = _handler.Requests.Single();
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/otp");
        using var body = JsonDocument.Parse(request.Body!);
        body.RootElement.GetProperty("create_user").GetBoolean().Should().BeFalse();
    }

    [Theory]
    [InlineData("signup")]
    [InlineData("email")]
    [InlineData("recovery")]
    public async Task Verify_sends_the_type_the_address_and_the_code(string type)
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.VerifyAsync(type, "a@b.fr", "123456");

        // Assert
        var request = _handler.Requests.Single();
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/verify");
        using var body = JsonDocument.Parse(request.Body!);
        body.RootElement.GetProperty("type").GetString().Should().Be(type);
        body.RootElement.GetProperty("email").GetString().Should().Be("a@b.fr");
        body.RootElement.GetProperty("token").GetString().Should().Be("123456");
    }

    [Fact]
    public async Task UpdatePassword_uses_the_access_token_as_bearer()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.UpdatePasswordAsync("access-9", "nouveaumdp1");

        // Assert
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Put);
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/user");
        request.Bearer.Should().Be("access-9");
    }

    [Fact]
    public async Task SignOut_only_ends_the_session_of_this_device()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.SignOutAsync("access-9");

        // Assert
        var request = _handler.Requests.Single();
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/logout?scope=local");
        request.Bearer.Should().Be("access-9");
    }

    [Theory]
    [InlineData(400, """{"error_code":"invalid_credentials"}""", AuthError.InvalidCredentials)]
    [InlineData(400, """{"error":"invalid_grant","error_description":"Invalid login credentials"}""",
        AuthError.InvalidCredentials)]
    [InlineData(400, """{"error_code":"email_not_confirmed"}""", AuthError.EmailNotConfirmed)]
    [InlineData(403, """{"error_code":"otp_expired"}""", AuthError.InvalidCode)]
    [InlineData(400, """{"msg":"Token has expired or is invalid"}""", AuthError.InvalidCode)]
    [InlineData(422, """{"error_code":"weak_password"}""", AuthError.WeakPassword)]
    [InlineData(422, """{"error_code":"user_already_exists"}""", AuthError.AccountExists)]
    [InlineData(422, """{"error_code":"otp_disabled"}""", AuthError.UnknownAccount)]
    [InlineData(429, """{"error_code":"over_email_send_rate_limit"}""", AuthError.RateLimited)]
    [InlineData(429, "", AuthError.RateLimited)]
    [InlineData(500, "", AuthError.Unknown)]
    [InlineData(400, "pas du json", AuthError.Unknown)]
    public async Task Errors_are_mapped_from_the_status_and_the_body(int status, string body, AuthError expected)
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json((HttpStatusCode)status, body);

        // Act
        var call = await CreateClient().SignInWithPasswordAsync("a@b.fr", "motdepasse1");

        // Assert
        call.Error.Should().Be(expected);
        call.Session.Should().BeNull();
    }

    [Fact]
    public async Task A_network_failure_is_reported_as_offline()
    {
        // Arrange
        _handler.Fail();

        // Act
        var call = await CreateClient().SignInWithPasswordAsync("a@b.fr", "motdepasse1");

        // Assert
        call.Error.Should().Be(AuthError.Offline);
    }

    [Theory]
    [InlineData(400, AuthError.SessionExpired)]
    [InlineData(401, AuthError.SessionExpired)]
    [InlineData(500, AuthError.Unknown)]
    [InlineData(429, AuthError.RateLimited)]
    public async Task Refresh_only_says_the_session_expired_when_the_token_is_refused(int status, AuthError expected)
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json((HttpStatusCode)status, "{}");

        // Act
        var call = await CreateClient().RefreshAsync("refresh-1");

        // Assert
        call.Error.Should().Be(expected);
        using var body = JsonDocument.Parse(_handler.Requests.Single().Body!);
        body.RootElement.GetProperty("refresh_token").GetString().Should().Be("refresh-1");
        _handler.Requests.Single().Uri.ToString().Should().Be($"{Url}/auth/v1/token?grant_type=refresh_token");
    }

    [Fact]
    public async Task Refresh_keeps_a_network_failure_as_offline()
    {
        // Arrange
        _handler.Fail();

        // Act
        var call = await CreateClient().RefreshAsync("refresh-1");

        // Assert
        call.Error.Should().Be(AuthError.Offline);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_project_is_not_configured()
    {
        // Arrange
        var client = CreateClient(new AuthOptions());

        // Act
        var call = await client.SignInWithPasswordAsync("a@b.fr", "motdepasse1");

        // Assert
        call.Error.Should().Be(AuthError.NotConfigured);
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("signup")]
    [InlineData("recover")]
    [InlineData("otp")]
    public async Task Emails_send_the_user_back_to_the_app_page_when_one_is_configured(string path)
    {
        // Arrange
        var options = new AuthOptions
        {
            SupabaseUrl = Url,
            PublishableKey = Key,
            RedirectUrl = "https://masoltani.github.io/alfariq/compte/lien",
        };
        var client = CreateClient(options);

        // Act
        _ = path switch
        {
            "signup" => await client.SignUpAsync("a@b.fr", "motdepasse1"),
            "recover" => await client.RecoverAsync("a@b.fr"),
            _ => await client.SendCodeAsync("a@b.fr"),
        };

        // Assert
        _handler.Requests.Single().Uri.ToString().Should().Be(
            $"{Url}/auth/v1/{path}?redirect_to=https%3A%2F%2Fmasoltani.github.io%2Falfariq%2Fcompte%2Flien");
    }

    [Fact]
    public async Task CompleteLink_reads_the_user_with_the_link_token_and_builds_the_session()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, """{"id":"user-7","email":"ali@example.com"}""");
        var link = new AuthLink("signup", "access-link", "refresh-link", 1800, null, null);

        // Act
        var call = await CreateClient().CompleteLinkAsync(link);

        // Assert
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Get);
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/user");
        request.Bearer.Should().Be("access-link");
        call.Session.Should().Be(new AuthSession(
            "access-link", "refresh-link", _clock.GetUtcNow().AddSeconds(1800), "user-7", "ali@example.com"));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task CompleteLink_with_a_refused_token_reports_an_invalid_link(int status)
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json((HttpStatusCode)status, "{}");
        var link = new AuthLink("signup", "access-link", "refresh-link", 1800, null, null);

        // Act
        var call = await CreateClient().CompleteLinkAsync(link);

        // Assert
        call.Error.Should().Be(AuthError.InvalidCode);
    }

    [Fact]
    public async Task CompleteLink_without_a_session_in_the_link_sends_nothing()
    {
        // Arrange
        var link = new AuthLink("signup", null, null, null, null, null);

        // Act
        var call = await CreateClient().CompleteLinkAsync(link);

        // Assert
        call.Error.Should().Be(AuthError.InvalidCode);
        _handler.Requests.Should().BeEmpty();
    }
}
