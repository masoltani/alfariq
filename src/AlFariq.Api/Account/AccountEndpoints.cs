using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>Les points d'entrée du compte (US-032) : exporter ses données, supprimer son compte.</summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/account/export", ExportAsync)
            .RequireAuthorization()
            .RequireRateLimiting(InvitationEndpoints.RateLimitPolicy);
        endpoints.MapPost("/account/delete", DeleteAsync)
            .RequireAuthorization()
            .RequireRateLimiting(InvitationEndpoints.RateLimitPolicy);
        return endpoints;
    }

    private static async Task<IResult> ExportAsync(HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var export = await service.ExportAsync(userId, cancellationToken);
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.ContentDisposition = "attachment; filename=\"alfariq-donnees-serveur.json\"";
            return Results.Json(export);
        });

    private static async Task<IResult> DeleteAsync(
        DeleteAccountRequest request, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var recent = RecentSignIn.IsRecent(http.User, http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow());
            return Results.Ok(await service.DeleteAsync(userId, request, recent, cancellationToken));
        });

    private static async Task<IResult> RunAsync(HttpContext http, Func<AccountService, Guid, Task<IResult>> action)
    {
        if (!Guid.TryParse(http.User.FindFirst("sub")?.Value, out var userId))
        {
            return Problem(401, "unauthorized", "Jeton sans identifiant.");
        }

        if (http.RequestServices.GetService<AccountService>() is not { } service)
        {
            return Problem(503, "unavailable", "La base n'est pas configurée.");
        }

        try
        {
            return await action(service, userId);
        }
        catch (InvitationRequestException exception)
        {
            return Problem(exception.Status, exception.Code, exception.Message);
        }
    }

    private static IResult Problem(int status, string code, string detail) => Results.Problem(
        statusCode: status,
        detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
