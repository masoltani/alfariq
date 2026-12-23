using System.Net;
using System.Security.Claims;
using System.Text.Json;
using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api;

/// <summary>La configuration de la suppression de compte : l'adresse de Supabase et la clé d'administration.</summary>
/// <param name="SupabaseUrl">L'adresse du projet Supabase.</param>
/// <param name="ServiceRoleKey">La clé « service_role » : un secret, jamais dans le dépôt, jamais envoyée à l'appli.</param>
public sealed record AccountOptions(string? SupabaseUrl, string? ServiceRoleKey)
{
    public bool CanDeleteUsers => !string.IsNullOrWhiteSpace(SupabaseUrl) && !string.IsNullOrWhiteSpace(ServiceRoleKey);

    public static AccountOptions From(IConfiguration configuration) => new(
        configuration["Supabase:Url"]?.Trim().TrimEnd('/'),
        configuration["Supabase:ServiceRoleKey"]?.Trim());
}

/// <summary>Supprime un compte dans Supabase Auth (API d'administration).</summary>
public interface ISupabaseAdmin
{
    /// <exception cref="InvitationRequestException">Supabase n'a pas pu supprimer le compte.</exception>
    Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed class SupabaseAdmin : ISupabaseAdmin
{
    private readonly HttpClient _http;
    private readonly AccountOptions _options;

    public SupabaseAdmin(HttpClient http, AccountOptions options)
    {
        _http = http;
        _options = options;
    }

    public async Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{_options.SupabaseUrl}/auth/v1/admin/users/{userId}");
        request.Headers.Add("apikey", _options.ServiceRoleKey);
        request.Headers.Authorization = new("Bearer", _options.ServiceRoleKey);
        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);

            // Un compte déjà supprimé est un compte supprimé : le même appel peut être rejoué.
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            {
                throw new InvitationRequestException(502, "auth_unavailable", "Le service de comptes n'a pas supprimé le compte.");
            }
        }
        catch (HttpRequestException)
        {
            throw new InvitationRequestException(502, "auth_unavailable", "Le service de comptes est injoignable.");
        }
    }
}

/// <summary>Quand la personne s'est-elle authentifiée pour la dernière fois ? Lu dans le jeton de Supabase (<c>amr</c>).</summary>
public static class RecentSignIn
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>Le dernier moment où le jeton dit que la personne a prouvé qui elle est (mot de passe, code, lien) ; null sinon.</summary>
    public static DateTimeOffset? LastSignInOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        long? latest = null;
        foreach (var claim in user.FindAll("amr"))
        {
            try
            {
                using var document = JsonDocument.Parse(claim.Value);
                var items = document.RootElement.ValueKind == JsonValueKind.Array
                    ? document.RootElement.EnumerateArray().ToList()
                    : [document.RootElement];
                foreach (var item in items)
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("timestamp", out var stamp)
                        && stamp.ValueKind == JsonValueKind.Number
                        && stamp.TryGetInt64(out var seconds)
                        && (latest is null || seconds > latest))
                    {
                        latest = seconds;
                    }
                }
            }
            catch (JsonException)
            {
                // Une valeur illisible ne prouve rien.
            }
        }

        return latest is { } value ? DateTimeOffset.FromUnixTimeSeconds(value) : null;
    }

    public static bool IsRecent(ClaimsPrincipal user, DateTimeOffset now) =>
        LastSignInOf(user) is { } at && now - at <= Window && at <= now.AddMinutes(1);
}

/// <summary>Export et suppression d'un compte (US-032).</summary>
public sealed class AccountService
{
    private readonly IAccountStore _store;
    private readonly ISupabaseAdmin _admin;
    private readonly AccountOptions _options;
    private readonly TimeProvider _clock;

    public AccountService(IAccountStore store, ISupabaseAdmin admin, AccountOptions options, TimeProvider clock)
    {
        _store = store;
        _admin = admin;
        _options = options;
        _clock = clock;
    }

    public Task<AccountExport> ExportAsync(Guid userId, CancellationToken cancellationToken) =>
        _store.ExportAsync(userId, _clock.GetUtcNow(), cancellationToken);

    /// <summary>
    /// Supprime le compte. L'ordre compte : on vérifie tout avant de toucher aux données, puis on supprime les données,
    /// puis le compte d'authentification. Si ce dernier échoue, la personne rejoue la demande (rien à supprimer, le
    /// compte part).
    /// </summary>
    /// <exception cref="InvitationRequestException">
    /// <c>invalid</c> sans confirmation ; <c>reauth_required</c> sans connexion récente ; <c>unavailable</c> si la
    /// suppression n'est pas configurée ; <c>auth_unavailable</c> si Supabase refuse.
    /// </exception>
    public async Task<AccountDeleted> DeleteAsync(
        Guid userId, DeleteAccountRequest? request, bool recentSignIn, CancellationToken cancellationToken)
    {
        if (request is not { Confirm: true })
        {
            throw new InvitationRequestException(400, "invalid", "La suppression doit être confirmée.");
        }

        if (!recentSignIn)
        {
            throw new InvitationRequestException(403, "reauth_required", "Reconnecte-toi pour supprimer ton compte.");
        }

        if (!_options.CanDeleteUsers)
        {
            throw new InvitationRequestException(503, "unavailable", "La suppression de compte n'est pas configurée.");
        }

        var result = await _store.DeleteAsync(userId, cancellationToken);
        await _admin.DeleteUserAsync(userId, cancellationToken);
        return result;
    }
}
