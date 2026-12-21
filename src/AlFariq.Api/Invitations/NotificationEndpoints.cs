using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>Les points d'entrée des notifications (US-031). Chacun ne parle que de la personne connectée.</summary>
public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/notifications", ListAsync)
            .RequireAuthorization()
            .RequireRateLimiting(InvitationEndpoints.RateLimitPolicy);
        endpoints.MapGet("/notifications/unread", UnreadAsync)
            .RequireAuthorization()
            .RequireRateLimiting(InvitationEndpoints.RateLimitPolicy);
        endpoints.MapPost("/notifications/read", MarkReadAsync)
            .RequireAuthorization()
            .RequireRateLimiting(InvitationEndpoints.RateLimitPolicy);
        return endpoints;
    }

    private static Task<IResult> ListAsync(HttpContext http, CancellationToken cancellationToken) =>
        RunAsync(http, async (service, userId) =>
        {
            var list = await service.ListAsync(userId, cancellationToken);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(list);
        });

    private static Task<IResult> UnreadAsync(HttpContext http, CancellationToken cancellationToken) =>
        RunAsync(http, async (service, userId) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new UnreadCount(await service.UnreadAsync(userId, cancellationToken)));
        });

    private static Task<IResult> MarkReadAsync(
        MarkReadRequest request, HttpContext http, CancellationToken cancellationToken) =>
        RunAsync(http, async (service, userId) =>
            Results.Ok(await service.MarkReadAsync(userId, request, cancellationToken)));

    private static async Task<IResult> RunAsync(HttpContext http, Func<NotificationService, Guid, Task<IResult>> action)
    {
        if (!Guid.TryParse(http.User.FindFirst("sub")?.Value, out var userId))
        {
            return Problem(401, "unauthorized", "Jeton sans identifiant.");
        }

        var service = http.RequestServices.GetService<NotificationService>();
        if (service is null)
        {
            return Problem(503, "unavailable", "La base de données n'est pas configurée.");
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
