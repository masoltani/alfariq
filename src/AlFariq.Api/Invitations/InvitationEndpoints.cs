using AlFariq.Domain;

namespace AlFariq.Api;

/// <summary>Les points d'entrée des invitations (US-026) et du partage de l'équipe aux membres (US-067).</summary>
public static class InvitationEndpoints
{
    /// <summary>Limite de débit : les liens servent à inviter des inconnus, on évite qu'on les essaie un à un.</summary>
    public const string RateLimitPolicy = "invitations";

    public static IEndpointRouteBuilder MapInvitationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapPost("/invitations", CreateAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/invitations", ListAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
        // US-070, lot 2 : l'effectif partagé, par le propriétaire (équipe) ou par un membre autorisé (adhésion).
        foreach (var prefix in new[] { "/invitations/team/{teamId:guid}/roster", "/invitations/joined/{invitationId:guid}/roster" })
        {
            endpoints.MapGet(prefix, GetRosterAsync)
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
            endpoints.MapPost(prefix, (RosterEditRequest request, HttpContext http) => RosterAsync(http, async (service, scope) =>
                Results.Ok(await service.AddRosterMemberAsync(scope, request, http.RequestAborted))))
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
            endpoints.MapPut(prefix + "/{memberId:guid}", (Guid memberId, RosterEditRequest request, HttpContext http) =>
                RosterAsync(http, async (service, scope) =>
                    Results.Ok(await service.UpdateRosterMemberAsync(scope, memberId, request, http.RequestAborted))))
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
            endpoints.MapDelete(prefix + "/{memberId:guid}", (Guid memberId, int expectedVersion, HttpContext http) =>
                RosterAsync(http, async (service, scope) =>
                {
                    await service.RemoveRosterMemberAsync(scope, memberId, expectedVersion, http.RequestAborted);
                    return Results.NoContent();
                }))
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
        }

        foreach (var prefix in new[] { "/invitations/team/{teamId:guid}/fixtures", "/invitations/joined/{invitationId:guid}/fixtures" })
        {
            endpoints.MapGet(prefix, GetFixturesAsync)
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
            endpoints.MapPost(prefix, (FixtureEditRequest request, HttpContext http) => RosterAsync(http, async (service, scope) =>
                Results.Ok(await service.AddFixtureAsync(scope, request, http.RequestAborted))))
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
            endpoints.MapPut(prefix + "/{fixtureId:guid}", (Guid fixtureId, FixtureEditRequest request, HttpContext http) =>
                RosterAsync(http, async (service, scope) =>
                    Results.Ok(await service.UpdateFixtureAsync(scope, fixtureId, request, http.RequestAborted))))
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
            endpoints.MapDelete(prefix + "/{fixtureId:guid}", (Guid fixtureId, int expectedVersion, HttpContext http) =>
                RosterAsync(http, async (service, scope) =>
                {
                    await service.RemoveFixtureAsync(scope, fixtureId, expectedVersion, http.RequestAborted);
                    return Results.NoContent();
                }))
                .RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
        }

        endpoints.MapDelete("/invitations/team/{teamId:guid}/fixtures", ReleaseFixturesAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapDelete("/invitations/team/{teamId:guid}/roster", ReleaseRosterAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/invitations/journal", JournalAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/invitations/joined/{invitationId:guid}/journal", JoinedJournalAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapDelete("/invitations/{id:guid}", RevokeAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPost("/invitations/accept", AcceptAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/invitations/joined", JoinedAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicy);

        // US-067 : l'organisateur publie l'équipe, les membres la lisent et peuvent se retirer.
        endpoints.MapPut("/invitations/shared/team/{teamId:guid}", PublishTeamAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapDelete("/invitations/shared/team/{teamId:guid}", StopSharingTeamAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPut("/invitations/shared/match/{matchId:guid}", PublishMatchAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapDelete("/invitations/shared/match/{matchId:guid}", StopSharingMatchAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPost("/invitations/shared/match/{matchId:guid}/promote", PromoteNextAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/invitations/joined/{invitationId:guid}/match", SharedMatchAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/invitations/joined/{invitationId:guid}/team", SharedTeamAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPost("/invitations/joined/{invitationId:guid}/respond", RespondAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPut("/invitations/team/{teamId:guid}/members/{memberId:guid}/role", SetMemberRoleAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPost("/invitations/joined/{invitationId:guid}/links", CreateMemberLinkAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapDelete("/invitations/joined/{invitationId:guid}", LeaveAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);

        // Sans compte : la personne voit l'aperçu avant de s'inscrire (RG-INV-03).
        endpoints.MapPost("/invitations/preview", PreviewAsync).RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/i/{token}", PageAsync).RequireRateLimiting(RateLimitPolicy);

        // US-030 : la page publique d'un match, lisible sans compte, et sa gestion par l'organisateur.
        endpoints.MapGet("/m/{token}", PublicMatchPageAsync).RequireRateLimiting(RateLimitPolicy);
        endpoints.MapPut("/public/match/{matchId:guid}", PublishPublicMatchAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapGet("/public/match/{matchId:guid}", PublicMatchStatusAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        endpoints.MapDelete("/public/match/{matchId:guid}", StopPublicMatchAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);
        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        CreateInvitationRequest request, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var created = await service.CreateAsync(userId, request, LinkBase(http), cancellationToken);
            return Results.Json(created, statusCode: StatusCodes.Status201Created);
        });

    private static async Task<IResult> ListAsync(
        InvitationTarget target, Guid targetId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.ListAsync(userId, target, targetId, cancellationToken)));

    private static async Task<IResult> RosterAsync(
        HttpContext http, Func<InvitationService, RosterScope, Task<IResult>> action) =>
        await RunAsync(http, async (service, userId) =>
        {
            var values = http.Request.RouteValues;
            var scope = values.TryGetValue("invitationId", out var invitation) && Guid.TryParse(invitation?.ToString(), out var invitationId)
                ? await service.MemberRosterScopeAsync(userId, invitationId, http.RequestAborted)
                : InvitationService.OwnerRosterScope(userId, Guid.Parse(values["teamId"]!.ToString()!));
            var result = await action(service, scope);
            http.Response.Headers.CacheControl = "no-store";
            return result;
        });

    private static Task<IResult> GetRosterAsync(HttpContext http, CancellationToken cancellationToken, bool peek = false) =>
        RosterAsync(http, async (service, scope) => Results.Ok(await service.GetRosterAsync(scope, cancellationToken, peek)));

    private static Task<IResult> GetFixturesAsync(HttpContext http, CancellationToken cancellationToken, bool peek = false) =>
        RosterAsync(http, async (service, scope) => Results.Ok(await service.GetFixturesAsync(scope, cancellationToken, peek)));

    private static async Task<IResult> ReleaseFixturesAsync(Guid teamId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.ReleaseFixturesAsync(userId, teamId, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "Le calendrier n'est pas géré sur le serveur."));

    private static async Task<IResult> ReleaseRosterAsync(Guid teamId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.ReleaseRosterAsync(userId, teamId, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "L'effectif n'est pas géré sur le serveur."));

    private static async Task<IResult> JournalAsync(
        InvitationTarget target, Guid targetId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var journal = await service.JournalAsync(userId, target, targetId, cancellationToken);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(journal);
        });

    private static async Task<IResult> JoinedJournalAsync(
        Guid invitationId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var journal = await service.JoinedJournalAsync(userId, invitationId, cancellationToken);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(journal);
        });

    private static async Task<IResult> RevokeAsync(Guid id, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.RevokeAsync(userId, id, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "Ce lien n'existe pas."));

    private static async Task<IResult> AcceptAsync(
        AcceptInvitationRequest request, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.AcceptAsync(userId, request, cancellationToken)));

    private static async Task<IResult> JoinedAsync(HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) => Results.Ok(await service.JoinedAsync(userId, cancellationToken)));

    private static async Task<IResult> PublishTeamAsync(
        Guid teamId, TeamSnapshot snapshot, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.PublishTeamAsync(userId, teamId, snapshot, cancellationToken)));

    private static async Task<IResult> StopSharingTeamAsync(
        Guid teamId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.StopSharingTeamAsync(userId, teamId, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "Cette équipe n'est pas partagée."));

    private static async Task<IResult> SharedTeamAsync(
        Guid invitationId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var team = await service.SharedTeamAsync(userId, invitationId, cancellationToken);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(team);
        });

    private static async Task<IResult> PublishMatchAsync(
        Guid matchId, MatchSnapshot snapshot, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.PublishMatchAsync(userId, matchId, snapshot, cancellationToken)));

    private static async Task<IResult> StopSharingMatchAsync(
        Guid matchId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.StopSharingMatchAsync(userId, matchId, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "Ce match n'est pas partagé."));

    private static async Task<IResult> SharedMatchAsync(
        Guid invitationId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
        {
            var match = await service.SharedMatchAsync(userId, invitationId, cancellationToken);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(match);
        });

    private static async Task<IResult> PromoteNextAsync(
        Guid matchId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(new PromotedResult(await service.PromoteNextAsync(userId, matchId, cancellationToken))));

    private static async Task<IResult> SetMemberRoleAsync(
        Guid teamId, Guid memberId, SetRoleRequest request, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(new SetRoleRequest(
                await service.SetMemberRoleAsync(userId, teamId, memberId, request, cancellationToken))));

    private static async Task<IResult> CreateMemberLinkAsync(
        Guid invitationId, CreateMemberLinkRequest request, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.CreateMemberLinkAsync(
                userId, invitationId, request, LinkBase(http), cancellationToken)));

    private static async Task<IResult> RespondAsync(
        Guid invitationId, RespondRequest request, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.RespondAsync(userId, invitationId, request, cancellationToken)));

    private static async Task<IResult> LeaveAsync(
        Guid invitationId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.LeaveAsync(userId, invitationId, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "Cette adhésion n'existe pas."));

    private static async Task<IResult> PreviewAsync(
        InvitationTokenRequest request, HttpContext http, CancellationToken cancellationToken)
    {
        var service = http.RequestServices.GetService<InvitationService>();
        if (service is null)
        {
            return Problem(503, "unavailable", "La base de données n'est pas configurée.");
        }

        var preview = await service.PreviewAsync(request?.Token, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return preview is null ? Problem(404, "not_found", "Ce lien n'existe pas.") : Results.Ok(preview);
    }

    private static async Task<IResult> PageAsync(string token, HttpContext http, CancellationToken cancellationToken)
    {
        var options = http.RequestServices.GetRequiredService<InvitationOptions>();
        var service = http.RequestServices.GetService<InvitationService>();
        var language = InvitationPage.LanguageOf(http.Request.Headers.AcceptLanguage);

        // Le jeton n'est jamais journalisé. Même un lien inconnu mène à l'appli, qui dira ce qu'il en est.
        var appLink = AppLink(options, token);
        var preview = service is null ? null : await service.PreviewAsync(token, cancellationToken);
        var html = preview is null
            ? InvitationPage.RenderUnknown(appLink, language)
            : InvitationPage.Render(preview, appLink, $"{LinkBase(http)}/i/{token}", language);

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        return Results.Content(html, "text/html; charset=utf-8", statusCode: preview is null ? 404 : 200);
    }

    private static async Task<IResult> PublishPublicMatchAsync(
        Guid matchId, PublicMatch page, bool? renew, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.PublishPublicMatchAsync(
                userId, matchId, page, LinkBase(http), renew == true, cancellationToken)));

    private static async Task<IResult> PublicMatchStatusAsync(
        Guid matchId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            Results.Ok(await service.PublicMatchStatusAsync(userId, matchId, cancellationToken)));

    private static async Task<IResult> StopPublicMatchAsync(
        Guid matchId, HttpContext http, CancellationToken cancellationToken) =>
        await RunAsync(http, async (service, userId) =>
            await service.StopPublicMatchAsync(userId, matchId, cancellationToken)
                ? Results.NoContent()
                : Problem(404, "not_found", "Ce match n'a pas de page publique."));

    private static async Task<IResult> PublicMatchPageAsync(string token, HttpContext http, CancellationToken cancellationToken)
    {
        var options = http.RequestServices.GetRequiredService<InvitationOptions>();
        var service = http.RequestServices.GetService<InvitationService>();
        var language = InvitationPage.LanguageOf(http.Request.Headers.AcceptLanguage);

        // Le jeton n'est jamais journalisé ; un lien inconnu ou désactivé ne dit rien de plus.
        var found = service is null ? null : await service.PublicMatchByTokenAsync(token, cancellationToken);
        var appLink = string.IsNullOrEmpty(options.AppUrl) ? "#" : options.AppUrl;
        var html = found is { } page
            ? PublicMatchHtml.Render(page.Page, page.PublishedAt, $"{LinkBase(http)}/m/{token}", appLink, language)
            : PublicMatchHtml.RenderUnknown(appLink, language);

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        return Results.Content(html, "text/html; charset=utf-8", statusCode: found is null ? 404 : 200);
    }

    private static async Task<IResult> RunAsync(HttpContext http, Func<InvitationService, Guid, Task<IResult>> action)
    {
        if (!Guid.TryParse(http.User.FindFirst("sub")?.Value, out var userId))
        {
            return Problem(401, "unauthorized", "Jeton sans identifiant.");
        }

        var service = http.RequestServices.GetService<InvitationService>();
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

    // Le lien partagé pointe vers l'API (adresse publique configurée, sinon celle de la requête).
    private static string LinkBase(HttpContext http) =>
        http.RequestServices.GetRequiredService<InvitationOptions>().PublicUrl is { Length: > 0 } configured
            ? configured
            : $"{http.Request.Scheme}://{http.Request.Host}";

    // Sans adresse d'appli configurée, la page reste lisible mais ne mène nulle part.
    private static string AppLink(InvitationOptions options, string token) =>
        string.IsNullOrEmpty(options.AppUrl) ? "#" : $"{options.AppUrl}/invitation/{Uri.EscapeDataString(token)}";

    private static IResult Problem(int status, string code, string detail) => Results.Problem(
        statusCode: status,
        detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
