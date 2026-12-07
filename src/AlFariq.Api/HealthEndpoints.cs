using System.Text.Json;
using AlFariq.Domain;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AlFariq.Api;

/// <summary>Les points de santé.</summary>
public static class HealthEndpoints
{
    /// <summary>Étiquette des vérifications de <c>/health/ready</c>.</summary>
    public const string ReadyTag = "ready";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        // Vivacité : le processus répond. Sans accès à la base, pour que l'hébergeur ne redémarre pas le service
        // à chaque coupure de la base. « commit » permet à la CI de vérifier que la bonne version tourne.
        endpoints.MapGet("/health", (IConfiguration configuration, IHostEnvironment environment) => Results.Ok(new
        {
            status = "Healthy",
            name = AppInfo.Name,
            version = AppInfo.Version,
            commit = configuration["RENDER_GIT_COMMIT"] ?? configuration["GIT_COMMIT"],
            environment = environment.EnvironmentName,
            time = DateTimeOffset.UtcNow,
        }));

        // Disponibilité : la base répond et ses migrations sont appliquées.
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(ReadyTag),
            ResponseWriter = WriteReadyAsync,
        });

        return endpoints;
    }

    private static Task WriteReadyAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var body = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new { status = entry.Value.Status.ToString(), detail = entry.Value.Description }),
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(body, Json));
    }
}
