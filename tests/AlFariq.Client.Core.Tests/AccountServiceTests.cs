using System.Net;
using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Client.Core.Auth;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public sealed class AccountServiceTests : IDisposable
{
    private const string Url = "https://abc.supabase.co";

    private readonly StubHttpHandler _handler = new();
    private readonly InMemorySessionStore _store = new();
    private readonly FakeClock _clock = new();
    private readonly AuthOptions _options = new() { SupabaseUrl = Url, PublishableKey = "sb_publishable_test" };
    private readonly AccountService _account;

    public AccountServiceTests()
    {
        var client = new SupabaseAuthClient(new HttpClient(_handler), _options, _clock);
        _account = new AccountService(client, _store, _options, _clock);
    }

    public void Dispose() => _account.Dispose();

    private AuthSession SessionExpiringIn(
        TimeSpan lifetime, string access = "access-old", string refresh = "refresh-old") =>
        new(access, refresh, _clock.GetUtcNow().Add(lifetime), "user-1", "a@b.fr");

    private void RespondWithSession(string access = "access-new", string refresh = "refresh-new") =>
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK,
            StubHttpHandler.SessionJson(access, refresh, _clock.GetUtcNow().AddHours(1)));

    [Fact]
    public async Task SignIn_keeps_the_session_on_the_device_and_tells_the_screens()
    {
        // Arrange
        RespondWithSession();
        var changes = 0;
        _account.Changed += () => changes++;

        // Act
        var result = await _account.SignInAsync("  Ali@Example.com ", "motdepasse1");

        // Assert
        result.Succeeded.Should().BeTrue();
        _account.Session!.AccessToken.Should().Be("access-new");
        _account.IsSignedIn.Should().BeTrue();
        _store.Saved.Should().Be(_account.Session);
        changes.Should().Be(1);
        using var body = JsonDocument.Parse(_handler.Requests.Single().Body!);
        body.RootElement.GetProperty("email").GetString().Should().Be("ali@example.com");
    }

    [Fact]
    public async Task SignIn_with_a_wrong_password_stores_nothing()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.BadRequest, """{"error_code":"invalid_credentials"}""");

        // Act
        var result = await _account.SignInAsync("a@b.fr", "mauvais");

        // Assert
        result.Error.Should().Be(AuthError.InvalidCredentials);
        _account.Session.Should().BeNull();
        _store.Saved.Should().BeNull();
    }

    [Fact]
    public async Task SignUp_waits_for_the_emailed_code_before_signing_in()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, """{"id":"u1","email":"a@b.fr"}""");

        // Act
        var result = await _account.SignUpAsync("a@b.fr", "motdepasse1");

        // Assert
        result.Should().Be(AuthResult.Sent);
        _account.Session.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmSignUp_with_the_code_signs_the_user_in()
    {
        // Arrange
        RespondWithSession();

        // Act
        var result = await _account.ConfirmSignUpAsync("a@b.fr", "123456");

        // Assert
        result.Should().Be(AuthResult.SignedIn);
        using var body = JsonDocument.Parse(_handler.Requests.Single().Body!);
        body.RootElement.GetProperty("type").GetString().Should().Be("signup");
        _account.Session.Should().NotBeNull();
    }

    [Fact]
    public async Task SignInWithCode_verifies_an_email_code()
    {
        // Arrange
        RespondWithSession();

        // Act
        var result = await _account.SignInWithCodeAsync("a@b.fr", "654321");

        // Assert
        result.Should().Be(AuthResult.SignedIn);
        using var body = JsonDocument.Parse(_handler.Requests.Single().Body!);
        body.RootElement.GetProperty("type").GetString().Should().Be("email");
    }

    [Fact]
    public async Task A_wrong_code_does_not_sign_in()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(HttpStatusCode.Forbidden, """{"error_code":"otp_expired"}""");

        // Act
        var result = await _account.SignInWithCodeAsync("a@b.fr", "000000");

        // Assert
        result.Error.Should().Be(AuthError.InvalidCode);
        _account.Session.Should().BeNull();
    }

    [Fact]
    public async Task RequestSignInCode_does_not_reveal_which_addresses_have_an_account()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.UnprocessableEntity, """{"error_code":"otp_disabled"}""");

        // Act
        var result = await _account.RequestSignInCodeAsync("inconnu@b.fr");

        // Assert
        result.Should().Be(AuthResult.Sent);
    }

    [Fact]
    public async Task RequestSignInCode_reports_the_email_rate_limit()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.TooManyRequests, """{"error_code":"over_email_send_rate_limit"}""");

        // Act
        var result = await _account.RequestSignInCodeAsync("a@b.fr");

        // Assert
        result.Error.Should().Be(AuthError.RateLimited);
    }

    [Fact]
    public async Task ResetPassword_checks_the_code_then_changes_the_password_with_the_recovery_session()
    {
        // Arrange
        _handler.Respond = request => request.Method == HttpMethod.Put
            ? StubHttpHandler.Json(HttpStatusCode.OK, "{}")
            : StubHttpHandler.Json(
                HttpStatusCode.OK,
                StubHttpHandler.SessionJson("access-recovery", "refresh-recovery", _clock.GetUtcNow().AddHours(1)));

        // Act
        var result = await _account.ResetPasswordAsync("a@b.fr", "123456", "nouveaumdp1");

        // Assert
        result.Should().Be(AuthResult.SignedIn);
        _handler.Requests.Should().HaveCount(2);
        _handler.Requests[0].Uri.AbsolutePath.Should().Be("/auth/v1/verify");
        _handler.Requests[1].Method.Should().Be(HttpMethod.Put);
        _handler.Requests[1].Bearer.Should().Be("access-recovery");
        using var body = JsonDocument.Parse(_handler.Requests[1].Body!);
        body.RootElement.GetProperty("password").GetString().Should().Be("nouveaumdp1");
        _account.Session!.AccessToken.Should().Be("access-recovery");
    }

    [Fact]
    public async Task ResetPassword_with_a_refused_password_does_not_leave_a_session_open()
    {
        // Arrange
        _handler.Respond = request => request.Method == HttpMethod.Put
            ? StubHttpHandler.Json(HttpStatusCode.UnprocessableEntity, """{"error_code":"weak_password"}""")
            : StubHttpHandler.Json(
                HttpStatusCode.OK,
                StubHttpHandler.SessionJson("access-recovery", "refresh-recovery", _clock.GetUtcNow().AddHours(1)));

        // Act
        var result = await _account.ResetPasswordAsync("a@b.fr", "123456", "motdepasse1");

        // Assert
        result.Error.Should().Be(AuthError.WeakPassword);
        _account.Session.Should().BeNull();
        _store.Saved.Should().BeNull();
    }

    [Fact]
    public async Task Initialize_restores_a_fresh_session_without_any_network_call()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(40));

        // Act
        await _account.InitializeAsync();

        // Assert
        _account.Session.Should().Be(_store.Saved);
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Initialize_renews_a_session_that_is_about_to_expire()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(2));
        RespondWithSession("access-renewed", "refresh-renewed");

        // Act
        await _account.InitializeAsync();

        // Assert
        _account.Session!.AccessToken.Should().Be("access-renewed");
        _store.Saved!.RefreshToken.Should().Be("refresh-renewed");
        using var body = JsonDocument.Parse(_handler.Requests.Single().Body!);
        body.RootElement.GetProperty("refresh_token").GetString().Should().Be("refresh-old");
    }

    [Fact]
    public async Task Offline_the_user_stays_signed_in_even_when_the_access_token_has_expired()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(-30));
        _handler.Fail();

        // Act
        await _account.InitializeAsync();
        var token = await _account.GetAccessTokenAsync();

        // Assert
        _account.IsSignedIn.Should().BeTrue();
        _store.Saved.Should().NotBeNull();
        token.Should().BeNull("un jeton expiré ne doit pas être envoyé à l'API");
    }

    [Fact]
    public async Task A_server_error_during_renewal_keeps_the_session()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(1));
        _handler.Respond = _ => StubHttpHandler.Json(HttpStatusCode.ServiceUnavailable, "");

        // Act
        await _account.InitializeAsync();

        // Assert
        _account.IsSignedIn.Should().BeTrue();
    }

    [Fact]
    public async Task A_refused_refresh_token_signs_the_user_out_and_clears_the_device()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(1));
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.BadRequest, """{"error_code":"refresh_token_not_found"}""");

        // Act
        await _account.InitializeAsync();

        // Assert
        _account.Session.Should().BeNull();
        _store.Saved.Should().BeNull();
    }

    [Fact]
    public async Task Simultaneous_renewals_send_a_single_request()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(1));
        await _account.InitializeAsync();
        _handler.Requests.Clear();
        RespondWithSession();

        // Act
        await Task.WhenAll(
            _account.RefreshIfNeededAsync(),
            _account.RefreshIfNeededAsync(),
            _account.GetAccessTokenAsync());

        // Assert
        _handler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetAccessToken_gives_the_current_token_when_it_is_still_valid()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(30), access: "access-ok");
        await _account.InitializeAsync();

        // Act
        var token = await _account.GetAccessTokenAsync();

        // Assert
        token.Should().Be("access-ok");
    }

    [Fact]
    public async Task SignOut_works_without_network_and_leaves_local_data_alone()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(30));
        await _account.InitializeAsync();
        _handler.Fail();

        // Act
        await _account.SignOutAsync();

        // Assert
        _account.Session.Should().BeNull();
        _store.Saved.Should().BeNull();
        _store.ClearCount.Should().Be(1);
    }

    [Fact]
    public async Task SignOut_also_ends_the_session_on_the_server_for_this_device_only()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(30), access: "access-ok");
        await _account.InitializeAsync();

        // Act
        await _account.SignOutAsync();

        // Assert
        var request = _handler.Requests.Single();
        request.Uri.ToString().Should().Be($"{Url}/auth/v1/logout?scope=local");
        request.Bearer.Should().Be("access-ok");
    }

    [Fact]
    public async Task Without_configuration_the_account_does_nothing_and_the_app_stays_usable()
    {
        // Arrange
        var options = new AuthOptions();
        var client = new SupabaseAuthClient(new HttpClient(_handler), options, _clock);
        using var account = new AccountService(client, _store, options, _clock);
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(30));

        // Act
        await account.InitializeAsync();
        var result = await account.SignInAsync("a@b.fr", "motdepasse1");

        // Assert
        account.IsConfigured.Should().BeFalse();
        account.Session.Should().BeNull();
        result.Error.Should().Be(AuthError.NotConfigured);
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task SignInWithLink_opens_the_session_found_in_the_link()
    {
        // Arrange
        _handler.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK, """{"id":"user-7","email":"ali@example.com"}""");
        var link = new AuthLink("signup", "access-link", "refresh-link", 3600, null, null);

        // Act
        var result = await _account.SignInWithLinkAsync(link);

        // Assert
        result.Should().Be(AuthResult.SignedIn);
        _account.Session!.Email.Should().Be("ali@example.com");
        _store.Saved.Should().Be(_account.Session);
    }

    [Theory]
    [InlineData("otp_expired", AuthError.InvalidCode)]
    [InlineData("access_denied", AuthError.InvalidCode)]
    [InlineData("server_error", AuthError.Unknown)]
    public async Task SignInWithLink_reports_the_error_carried_by_the_link_without_any_request(
        string errorCode, AuthError expected)
    {
        // Arrange
        var link = new AuthLink(null, null, null, null, errorCode, "description");

        // Act
        var result = await _account.SignInWithLinkAsync(link);

        // Assert
        result.Error.Should().Be(expected);
        _handler.Requests.Should().BeEmpty();
        _account.Session.Should().BeNull();
    }

    [Fact]
    public async Task ChangePassword_uses_the_session_opened_by_the_recovery_link()
    {
        // Arrange
        _store.Saved = SessionExpiringIn(TimeSpan.FromMinutes(30), access: "access-ok");
        await _account.InitializeAsync();

        // Act
        var result = await _account.ChangePasswordAsync("nouveaumdp1");

        // Assert
        result.Should().Be(AuthResult.SignedIn);
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Put);
        request.Bearer.Should().Be("access-ok");
    }

    [Fact]
    public async Task ChangePassword_without_a_session_asks_to_sign_in_again()
    {
        // Arrange
        // Act
        var result = await _account.ChangePasswordAsync("nouveaumdp1");

        // Assert
        result.Error.Should().Be(AuthError.SessionExpired);
        _handler.Requests.Should().BeEmpty();
    }
}
