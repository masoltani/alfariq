using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>Le point d'entrée de la synchronisation (US-022).</summary>
public static class SyncEndpoints
{
    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapPost("/sync", HandleAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> HandleAsync(
        SyncRequest request, HttpContext http, CancellationToken cancellationToken)
    {
        // Le jeton est valide (signature, émetteur, audience, durée) ; son « sub » est l'identifiant du compte.
        if (!Guid.TryParse(http.User.FindFirst("sub")?.Value, out var userId))
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, detail: "Jeton sans identifiant.");
        }

        // Sans base configurée, le service n'est pas enregistré : l'API répond, mais ne peut pas synchroniser.
        var service = http.RequestServices.GetService<SyncService>();
        if (service is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                detail: "La base de données n'est pas configurée.");
        }

        try
        {
            return Results.Ok(await service.SyncAsync(userId, request, cancellationToken));
        }
        catch (SyncRequestException exception)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: exception.Message);
        }
    }
}
