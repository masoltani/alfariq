using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlFariq.Application.Sync;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Sync;

/// <summary>Le résultat d'un appel : une réponse, ou la cause de l'échec.</summary>
/// <param name="Response">La réponse du serveur ; null si l'appel a échoué.</param>
/// <param name="Problem">Pourquoi il a échoué ; null en cas de succès ou de réseau absent.</param>
/// <param name="Offline">Vrai si le serveur n'a pas pu être joint (pas de réseau, délai dépassé).</param>
public sealed record SyncCall(SyncResponse? Response, SyncProblem? Problem, bool Offline);

/// <summary>Appelle <c>POST /sync</c> de l'API (US-022).</summary>
public sealed class SyncApiClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly SyncOptions _options;

    public SyncApiClient(HttpClient http, SyncOptions options)
    {
        _http = http;
        _options = options;
    }

    public async Task<SyncCall> SyncAsync(string accessToken, SyncRequest request, CancellationToken ct = default)
    {
        if (!_options.IsConfigured)
        {
            return new SyncCall(null, SyncProblem.Unexpected, false);
        }

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint("sync"))
            {
                Content = new StringContent(JsonSerializer.Serialize(request, Json), Encoding.UTF8, "application/json"),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await _http.SendAsync(message, ct);
            if (!response.IsSuccessStatusCode)
            {
                return new SyncCall(null, ProblemFor(response.StatusCode), false);
            }

            var body = await response.Content.ReadAsStringAsync(ct);
            var parsed = JsonSerializer.Deserialize<SyncResponse>(body, Json);
            return parsed is null || parsed.Results is null || parsed.Changes is null
                ? new SyncCall(null, SyncProblem.Server, false)
                : new SyncCall(parsed, null, false);
        }
        catch (HttpRequestException)
        {
            return new SyncCall(null, null, true);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // Délai dépassé : le serveur gratuit met du temps à se réveiller, on réessaiera.
            return new SyncCall(null, null, true);
        }
        catch (JsonException)
        {
            return new SyncCall(null, SyncProblem.Server, false);
        }
    }

    private static SyncProblem ProblemFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => SyncProblem.Unauthorized,
        HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.UnprocessableEntity
            => SyncProblem.Rejected,
        _ => SyncProblem.Server,
    };
}
