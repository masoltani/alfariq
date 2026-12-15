using System.Net;
using System.Text;
using AlFariq.Application.Auth;
using AlFariq.Client.Core.Auth;
using System.Text.Json;

namespace AlFariq.Client.Core.Tests;

internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? ApiKey, string? Bearer, string? Body);

/// <summary>Faux serveur Supabase Auth : garde les requêtes reçues et répond ce que le test demande.</summary>
internal sealed class StubHttpHandler : HttpMessageHandler
{
    public List<RecordedRequest> Requests { get; } = [];

    public Func<RecordedRequest, HttpResponseMessage> Respond { get; set; } = _ => Json(HttpStatusCode.OK, "{}");

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Le corps d'une session, comme Supabase le renvoie à la connexion et au renouvellement.</summary>
    public static string SessionJson(
    string access, string refresh, DateTimeOffset expiresAt, string email = "a@b.fr") =>
    JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["access_token"] = access,
        ["token_type"] = "bearer",
        ["expires_in"] = 3600,
        ["expires_at"] = expiresAt.ToUnixTimeSeconds(),
        ["refresh_token"] = refresh,
        ["user"] = new Dictionary<string, object> { ["id"] = "user-1", ["email"] = email },
    });

    public void Fail() => Respond = _ => throw new HttpRequestException("Failed to fetch");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        request.Headers.TryGetValues("apikey", out var keys);
        var recorded = new RecordedRequest(
            request.Method,
            request.RequestUri!,
            keys?.FirstOrDefault(),
            request.Headers.Authorization?.Parameter,
            body);
        Requests.Add(recorded);
        return Respond(recorded);
    }
}

internal sealed class InMemorySessionStore : ISessionStore
{
    public AuthSession? Saved { get; set; }

    public int ClearCount { get; private set; }

    public Task<AuthSession?> LoadAsync() => Task.FromResult(Saved);

    public Task SaveAsync(AuthSession session)
    {
        Saved = session;
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        Saved = null;
        ClearCount++;
        return Task.CompletedTask;
    }
}
