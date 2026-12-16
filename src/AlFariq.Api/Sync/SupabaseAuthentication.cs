using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace AlFariq.Api;

/// <summary>
/// Validation des jetons d'accès de Supabase Auth (US-022). L'API ne s'occupe pas de la connexion (la PWA appelle
/// Supabase directement, ADR 0005) : elle vérifie seulement que le jeton est authentique, et en lit l'utilisateur.
/// </summary>
public static class SupabaseAuthentication
{
    /// <summary>Audience des jetons des utilisateurs connectés.</summary>
    public const string Audience = "authenticated";

    /// <summary>
    /// Configuration : <c>Supabase:Url</c> (adresse du projet, obligatoire). Par défaut, les clés publiques sont lues à
    /// <c>{Url}/auth/v1/.well-known/jwks.json</c> (clés de signature asymétriques, le cas des projets récents).
    /// <c>Supabase:JwtSecret</c> (facultatif) ne sert qu'à un projet qui signe encore avec l'ancienne clé partagée
    /// HS256 : il remplace alors les clés publiques. Sans adresse, tous les jetons sont refusés.
    /// </summary>
    public static IServiceCollection AddSupabaseAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        var url = configuration["Supabase:Url"]?.Trim().TrimEnd('/');
        var secret = configuration["Supabase:JwtSecret"];
        var issuer = string.IsNullOrEmpty(url) ? null : url + "/auth/v1";

        IReadOnlyList<SecurityKey>? sharedKeys = string.IsNullOrEmpty(secret)
            ? null
            : [new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret))];
        var publicKeys = new SupabaseSigningKeys(issuer is null ? null : new Uri(issuer + "/.well-known/jwks.json"));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // Garde « sub » tel quel dans les claims, sans le renommer.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer ?? "https://non-configure.invalid",
                    ValidateAudience = true,
                    ValidAudience = Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    // Un seul type de clé accepté à la fois : une clé publique ne sert jamais de secret HS256.
                    ValidAlgorithms = sharedKeys is null
                        ? [SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.RsaSha256]
                        : [SecurityAlgorithms.HmacSha256],
                    IssuerSigningKeyResolver = (_, _, keyId, _) => sharedKeys ?? publicKeys.Resolve(keyId),
                };
            });
        services.AddAuthorization();
        return services;
    }
}

/// <summary>
/// Clés publiques de signature de Supabase, lues une fois puis gardées dix minutes. Une clé inconnue (rotation) fait
/// relire la liste, au plus une fois par minute.
/// </summary>
internal sealed class SupabaseSigningKeys
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MinimumRefresh = TimeSpan.FromMinutes(1);

    private readonly Uri? _address;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly object _gate = new();
    private IReadOnlyList<SecurityKey> _keys = [];
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public SupabaseSigningKeys(Uri? address) => _address = address;

    public IEnumerable<SecurityKey> Resolve(string? keyId)
    {
        if (_address is null)
        {
            return [];
        }

        lock (_gate)
        {
            var age = DateTimeOffset.UtcNow - _loadedAt;
            var unknown = keyId is not null && !_keys.Any(key => key.KeyId == keyId);
            if (age > Lifetime || (unknown && age > MinimumRefresh))
            {
                Load();
            }

            return _keys;
        }
    }

    private void Load()
    {
        // Une lecture ratée garde les clés connues et réessaie à la prochaine demande, après la durée minimale.
        _loadedAt = DateTimeOffset.UtcNow;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _address);
            using var response = _http.Send(request);
            response.EnsureSuccessStatusCode();
            using var reader = new StreamReader(response.Content.ReadAsStream());
            _keys = new JsonWebKeySet(reader.ReadToEnd()).GetSigningKeys().ToList();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException or InvalidOperationException
                or ArgumentException or System.Text.Json.JsonException)
        {
            // Pas de clés : le jeton est refusé (401) plutôt que l'API en panne.
        }
    }
}
