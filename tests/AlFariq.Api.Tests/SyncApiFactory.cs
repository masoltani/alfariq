using System.Security.Claims;
using System.Text;
using AlFariq.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AlFariq.Api.Tests;

/// <summary>
/// L'API en mémoire avec l'authentification Supabase configurée (clé partagée HS256 de test) et une base en mémoire.
/// La configuration passe par l'environnement : elle est lue dès le début du démarrage.
/// </summary>
public sealed class SyncApiFactory : WebApplicationFactory<Program>
{
    public const string Url = "https://test.supabase.example";
    public const string Secret = "0123456789-0123456789-0123456789-test-secret";

    public SyncApiFactory()
    {
        Environment.SetEnvironmentVariable("DATABASE_URL", null);
        Environment.SetEnvironmentVariable("Supabase__Url", Url);
        Environment.SetEnvironmentVariable("Supabase__JwtSecret", Secret);

        // US-026 : adresses publiques des liens d'invitation.
        Environment.SetEnvironmentVariable("Invitations__PublicUrl", InvitationPublicUrl);
        Environment.SetEnvironmentVariable("Invitations__AppUrl", InvitationAppUrl);
    }

    public const string InvitationPublicUrl = "https://api.example.test";
    public const string InvitationAppUrl = "https://app.example.test/alfariq";

    internal InMemorySyncStore Store { get; } = new();

    internal InMemoryInvitationStore Invitations { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ISyncStore>(Store);
            services.AddScoped<SyncService>();
            services.AddSingleton<IInvitationStore>(Invitations);
            services.AddScoped<InvitationService>();
        });

    /// <summary>Un jeton comme Supabase en émet ; chaque paramètre permet de le rendre invalide.</summary>
    public static string Token(
        Guid? subject,
        string issuer = Url + "/auth/v1",
        string audience = "authenticated",
        string secret = Secret,
        TimeSpan? lifetime = null)
    {
        var expires = DateTime.UtcNow + (lifetime ?? TimeSpan.FromHours(1));
        var claims = subject is null ? Array.Empty<Claim>() : [new Claim("sub", subject.Value.ToString())];
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = issuer,
            Audience = audience,
            NotBefore = DateTime.UtcNow.AddHours(-3),
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
