using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlFariq.Application.Auth;

namespace AlFariq.Client.Core.Auth;

/// <summary>Réponse d'un appel à Supabase Auth : une session, rien (réussi sans session) ou une erreur.</summary>
public sealed record AuthCall(
    AuthSession? Session = null, AuthError? Error = null, HttpStatusCode Status = default, string? Body = null)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Appels HTTP à Supabase Auth (GoTrue). Aucune logique de session ici : voir <see cref="AccountService"/>.
/// Les codes à usage unique envoyés par e-mail évitent les liens, qui s'ouvriraient dans le navigateur
/// et non dans la PWA installée.
/// </summary>
public sealed class SupabaseAuthClient
{
    private readonly HttpClient _http;
    private readonly AuthOptions _options;
    private readonly TimeProvider _time;

    public SupabaseAuthClient(HttpClient http, AuthOptions options, TimeProvider time)
    {
        _http = http;
        _options = options;
        _time = time;
    }

    public Task<AuthCall> SignUpAsync(string email, string password, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, WithRedirect("signup"), Body(("email", email), ("password", password)), null, ct);

    public Task<AuthCall> SignInWithPasswordAsync(string email, string password, CancellationToken ct = default) =>
        SendAsync(
            HttpMethod.Post, "token?grant_type=password", Body(("email", email), ("password", password)), null, ct);

    /// <summary>Un jeton refusé (4xx) donne <see cref="AuthError.SessionExpired"/>, pas une panne de réseau.</summary>
    public async Task<AuthCall> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var call = await SendAsync(
            HttpMethod.Post, "token?grant_type=refresh_token", Body(("refresh_token", refreshToken)), null, ct);
        return call.Error is AuthError.InvalidCredentials or AuthError.InvalidCode or AuthError.Unknown
               && call.Status is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            ? new AuthCall(Error: AuthError.SessionExpired)
            : call;
    }

    /// <summary>Envoie un code de connexion ; ne crée pas de compte.</summary>
    public Task<AuthCall> SendCodeAsync(string email, CancellationToken ct = default) =>
        SendAsync(
            HttpMethod.Post,
            WithRedirect("otp"),
            new Dictionary<string, object?> { ["email"] = email, ["create_user"] = false },
            null,
            ct);

    /// <param name="type"><c>signup</c>, <c>email</c> (connexion) ou <c>recovery</c>.</param>
    public Task<AuthCall> VerifyAsync(string type, string email, string code, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "verify", Body(("type", type), ("email", email), ("token", code)), null, ct);

    public Task<AuthCall> RecoverAsync(string email, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, WithRedirect("recover"), Body(("email", email)), null, ct);

    /// <summary>
    /// Termine un lien d'e-mail : le fragment de l'adresse donne les jetons, il manque l'identité, lue ici.
    /// Un jeton refusé donne <see cref="AuthError.InvalidCode"/> (lien expiré ou déjà utilisé).
    /// </summary>
    public async Task<AuthCall> CompleteLinkAsync(AuthLink link, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        if (!link.HasSession)
        {
            return new AuthCall(Error: AuthError.InvalidCode);
        }

        var call = await SendAsync(HttpMethod.Get, "user", null, link.AccessToken, ct);
        if (call.Error is { } error)
        {
            return call.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? new AuthCall(Error: AuthError.InvalidCode)
                : new AuthCall(Error: error);
        }

        string? id = null;
        string? email = null;
        try
        {
            using var document = JsonDocument.Parse(call.Body ?? string.Empty);
            id = GetString(document.RootElement, "id");
            email = GetString(document.RootElement, "email");
        }
        catch (JsonException)
        {
            // Réponse illisible : traitée comme une erreur plus bas.
        }

        if (string.IsNullOrEmpty(id))
        {
            return new AuthCall(Error: AuthError.Unknown);
        }

        var session = new AuthSession(
            link.AccessToken!,
            link.RefreshToken!,
            _time.GetUtcNow().AddSeconds(link.ExpiresIn ?? 3600),
            id,
            email ?? string.Empty);
        return new AuthCall(session);
    }

    public Task<AuthCall> UpdatePasswordAsync(string accessToken, string password, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, "user", Body(("password", password)), accessToken, ct);

    /// <summary>Termine seulement cette session (<c>scope=local</c>), pas celles des autres appareils.</summary>
    public Task<AuthCall> SignOutAsync(string accessToken, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "logout?scope=local", null, accessToken, ct);

    // Adresse où Supabase renvoie après un lien d'e-mail, si l'appli en a une (voir AuthOptions.RedirectUrl).
    private string WithRedirect(string path) =>
        string.IsNullOrWhiteSpace(_options.RedirectUrl)
            ? path
            : $"{path}?redirect_to={Uri.EscapeDataString(_options.RedirectUrl.Trim())}";

    // Dictionnaires plutôt que types anonymes : la réduction du code à la publication ne les altère pas.
    private static Dictionary<string, object?> Body(params (string Key, string Value)[] fields) =>
        fields.ToDictionary(field => field.Key, field => (object?)field.Value);

    private async Task<AuthCall> SendAsync(
        HttpMethod method, string path, object? body, string? bearer, CancellationToken ct)
    {
        if (!_options.IsConfigured)
        {
            return new AuthCall(Error: AuthError.NotConfigured);
        }

        try
        {
            using var request = new HttpRequestMessage(method, _options.Endpoint(path));
            request.Headers.Add("apikey", _options.PublishableKey!.Trim());
            if (bearer is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }

            if (body is not null)
            {
                request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            }

            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            return response.IsSuccessStatusCode
                ? new AuthCall(ParseSession(text), Status: response.StatusCode, Body: text)
                : new AuthCall(Error: MapError(response.StatusCode, text), Status: response.StatusCode);
        }
        catch (HttpRequestException)
        {
            return new AuthCall(Error: AuthError.Offline);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // Délai dépassé.
            return new AuthCall(Error: AuthError.Offline);
        }
    }

    private AuthSession? ParseSession(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var accessToken = GetString(root, "access_token");
            var refreshToken = GetString(root, "refresh_token");
            if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(refreshToken))
            {
                return null;
            }

            var user = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("user", out var u) ? u : default;
            var lifetime = root.TryGetProperty("expires_in", out var inSeconds) && inSeconds.TryGetInt64(out var s)
                ? s
                : 3600;
            var expiresAt = root.TryGetProperty("expires_at", out var at) && at.TryGetInt64(out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : _time.GetUtcNow().AddSeconds(lifetime);

            return new AuthSession(
                accessToken, refreshToken, expiresAt, GetString(user, "id") ?? string.Empty,
                GetString(user, "email") ?? string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static AuthError MapError(HttpStatusCode status, string body)
    {
        string? code = null;
        string? message = null;
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            code = GetString(root, "error_code");
            message = GetString(root, "msg") ?? GetString(root, "message") ?? GetString(root, "error_description");
        }
        catch (JsonException)
        {
            // Corps vide ou pas en JSON : on s'appuie sur le code HTTP.
        }

        var byCode = code switch
        {
            "invalid_credentials" => AuthError.InvalidCredentials,
            "email_not_confirmed" => AuthError.EmailNotConfirmed,
            "otp_expired" or "otp_invalid" => AuthError.InvalidCode,
            "weak_password" => AuthError.WeakPassword,
            "validation_failed" or "email_address_invalid" => AuthError.InvalidEmail,
            "user_already_exists" or "email_exists" => AuthError.AccountExists,
            "signup_disabled" or "otp_disabled" or "user_not_found" => AuthError.UnknownAccount,
            "over_email_send_rate_limit" or "over_request_rate_limit" or "over_sms_send_rate_limit"
                => AuthError.RateLimited,
            "refresh_token_not_found" or "refresh_token_already_used" or "session_not_found" or "session_expired"
                => AuthError.SessionExpired,
            _ => (AuthError?)null,
        };
        if (byCode is not null)
        {
            return byCode.Value;
        }

        if (status == HttpStatusCode.TooManyRequests)
        {
            return AuthError.RateLimited;
        }

        return message switch
        {
            not null when message.Contains("Invalid login credentials", StringComparison.OrdinalIgnoreCase)
                => AuthError.InvalidCredentials,
            not null when message.Contains("not confirmed", StringComparison.OrdinalIgnoreCase)
                => AuthError.EmailNotConfirmed,
            not null when message.Contains("expired or is invalid", StringComparison.OrdinalIgnoreCase)
                => AuthError.InvalidCode,
            not null when message.Contains("already registered", StringComparison.OrdinalIgnoreCase)
                => AuthError.AccountExists,
            _ => AuthError.Unknown,
        };
    }

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
