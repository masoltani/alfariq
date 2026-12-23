using System.Threading.RateLimiting;
using AlFariq.Api;
using AlFariq.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Render, Supabase et la CI donnent l'adresse de la base dans DATABASE_URL ; jamais dans un fichier du dépôt.
var databaseUrl = builder.Configuration["DATABASE_URL"] ?? builder.Configuration.GetConnectionString("Default");

// « dotnet AlFariq.Api.dll --migrate » : la CI applique les migrations avec un compte qui peut modifier le schéma.
if (args.Contains("--migrate"))
{
    return await MigrationCommand.RunAsync(
        builder.Configuration["MIGRATION_DATABASE_URL"] ?? databaseUrl, Console.Out);
}

// Render impose le port d'écoute par la variable PORT.
if (builder.Configuration["PORT"] is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

// Journaux : une ligne JSON par événement, avec l'identifiant de requête, lisibles dans les journaux de Render.
if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    });
}

builder.Services.AddAlFariqDatabase(databaseUrl);

// US-022 : les entités tiennent en quelques ko, 4 Mo suffisent largement à une requête de synchronisation.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 4 * 1024 * 1024);

// US-022 : jetons de Supabase Auth, et synchronisation (qui a besoin de la base).
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSupabaseAuthentication(builder.Configuration);
if (!string.IsNullOrWhiteSpace(databaseUrl))
{
    builder.Services.AddScoped<SyncService>();
    builder.Services.AddScoped<InvitationService>();
    builder.Services.AddScoped<NotificationService>();
    builder.Services.AddScoped<AccountService>();
}

// US-026 : où mène un lien d'invitation (adresses publiques, jamais de secret).
builder.Services.AddSingleton(InvitationOptions.From(builder.Configuration));

// US-032 : suppression de compte (la clé d'administration de Supabase est un secret : variable d'environnement).
builder.Services.AddSingleton(AccountOptions.From(builder.Configuration));
builder.Services.AddHttpClient<ISupabaseAdmin, SupabaseAdmin>(client => client.Timeout = TimeSpan.FromSeconds(15));

// Render place l'API derrière son répartiteur : sans ces en-têtes, toutes les personnes auraient la même adresse IP et
// partageraient la même limite de débit.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
});

// US-026 : limite de débit des invitations, par compte si la personne est connectée, sinon par adresse IP.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(InvitationEndpoints.RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirst("sub")?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "inconnu",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

// Toute erreur, y compris un 404, est une réponse « problem details » (RFC 9457) qui porte l'identifiant de requête
// à donner pour retrouver la ligne du journal.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: [HealthEndpoints.ReadyTag]);

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (origins.Length > 0)
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(origins)
        .AllowAnyHeader()
        .AllowAnyMethod()));
}

var app = builder.Build();

if (string.IsNullOrWhiteSpace(builder.Configuration["Supabase:Url"]))
{
    app.Logger.LogWarning(
        "Supabase:Url n'est pas renseigné : l'API refusera tous les jetons (synchronisation hors service).");
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (origins.Length > 0)
{
    app.UseCors();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthEndpoints();
app.MapSyncEndpoints();
app.MapInvitationEndpoints();
app.MapNotificationEndpoints();
app.MapAccountEndpoints();

await app.RunAsync();
return 0;

/// <summary>Rend le point d'entrée visible aux tests d'intégration.</summary>
public partial class Program;
