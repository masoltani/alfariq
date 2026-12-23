using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Invitations;

/// <summary>Appelle les points d'entrée d'invitation de l'API (US-026) et de partage de l'équipe (US-067).</summary>
public sealed class InvitationClient : IInvitationService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly SyncOptions _options;
    private readonly IAccountService _account;

    public InvitationClient(HttpClient http, SyncOptions options, IAccountService account)
    {
        _http = http;
        _options = options;
        _account = account;
    }

    public bool IsAvailable => _options.IsConfigured && _account.IsConfigured;

    public bool IsSignedIn => _account.Session is not null;

    public Task<InvitationResult<CreatedInvitation>> CreateAsync(
        CreateInvitationRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CreatedInvitation>(HttpMethod.Post, "invitations", request, signedIn: true, cancellationToken);

    public Task<InvitationResult<InvitationList>> ListAsync(
        InvitationTarget target, Guid targetId, CancellationToken cancellationToken = default) =>
        SendAsync<InvitationList>(
            HttpMethod.Get, $"invitations?target={target}&targetId={targetId}", null, signedIn: true, cancellationToken);

    public Task<InvitationResult<RosterView>> GetRosterAsync(
        RosterTarget target, CancellationToken cancellationToken = default, bool peek = false) =>
        SendAsync<RosterView>(
            HttpMethod.Get, peek ? $"{target.Path}?peek=true" : target.Path, null, signedIn: true, cancellationToken);

    public Task<InvitationResult<RosterMember>> AddRosterMemberAsync(
        RosterTarget target, RosterEditRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<RosterMember>(HttpMethod.Post, target.Path, request, signedIn: true, cancellationToken);

    public Task<InvitationResult<RosterMember>> UpdateRosterMemberAsync(
        RosterTarget target, Guid memberId, RosterEditRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<RosterMember>(HttpMethod.Put, $"{target.Path}/{memberId}", request, signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> RemoveRosterMemberAsync(
        RosterTarget target, Guid memberId, int expectedVersion, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"{target.Path}/{memberId}?expectedVersion={expectedVersion}", null, signedIn: true, cancellationToken);
        return result.Succeeded ? InvitationResult<bool>.Success(true) : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public async Task<InvitationResult<bool>> ReleaseRosterAsync(Guid teamId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, RosterTarget.OfTeam(teamId).Path, null, signedIn: true, cancellationToken);
        return result.Succeeded ? InvitationResult<bool>.Success(true) : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<FixtureView>> GetFixturesAsync(
        RosterTarget target, CancellationToken cancellationToken = default, bool peek = false) =>
        SendAsync<FixtureView>(
            HttpMethod.Get, peek ? $"{target.FixturesPath}?peek=true" : target.FixturesPath, null, signedIn: true, cancellationToken);

    public Task<InvitationResult<TeamFixture>> AddFixtureAsync(
        RosterTarget target, FixtureEditRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<TeamFixture>(HttpMethod.Post, target.FixturesPath, request, signedIn: true, cancellationToken);

    public Task<InvitationResult<TeamFixture>> UpdateFixtureAsync(
        RosterTarget target, Guid fixtureId, FixtureEditRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<TeamFixture>(HttpMethod.Put, $"{target.FixturesPath}/{fixtureId}", request, signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> RemoveFixtureAsync(
        RosterTarget target, Guid fixtureId, int expectedVersion, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"{target.FixturesPath}/{fixtureId}?expectedVersion={expectedVersion}", null, signedIn: true, cancellationToken);
        return result.Succeeded ? InvitationResult<bool>.Success(true) : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public async Task<InvitationResult<bool>> ReleaseFixturesAsync(Guid teamId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, RosterTarget.OfTeam(teamId).FixturesPath, null, signedIn: true, cancellationToken);
        return result.Succeeded ? InvitationResult<bool>.Success(true) : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<JournalList>> GetJournalAsync(
        InvitationTarget target, Guid targetId, CancellationToken cancellationToken = default) =>
        SendAsync<JournalList>(
            HttpMethod.Get, $"invitations/journal?target={target}&targetId={targetId}", null, signedIn: true, cancellationToken);

    public Task<InvitationResult<JournalList>> GetJoinedJournalAsync(
        Guid invitationId, CancellationToken cancellationToken = default) =>
        SendAsync<JournalList>(
            HttpMethod.Get, $"invitations/joined/{invitationId}/journal", null, signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"invitations/{id}", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<bool>.Success(true)
            : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<InvitationPreview>> PreviewAsync(
        string token, CancellationToken cancellationToken = default) =>
        SendAsync<InvitationPreview>(
            HttpMethod.Post, "invitations/preview", new InvitationTokenRequest(token), signedIn: false, cancellationToken);

    public Task<InvitationResult<AcceptedInvitation>> AcceptAsync(
        string token, string displayName, CancellationToken cancellationToken = default) =>
        SendAsync<AcceptedInvitation>(
            HttpMethod.Post,
            "invitations/accept",
            new AcceptInvitationRequest(token, displayName),
            signedIn: true,
            cancellationToken);

    public Task<InvitationResult<JoinedList>> JoinedAsync(CancellationToken cancellationToken = default) =>
        SendAsync<JoinedList>(HttpMethod.Get, "invitations/joined", null, signedIn: true, cancellationToken);

    public Task<InvitationResult<SnapshotPublished>> PublishTeamAsync(
        Guid teamId, TeamSnapshot snapshot, CancellationToken cancellationToken = default) =>
        SendAsync<SnapshotPublished>(
            HttpMethod.Put, $"invitations/shared/team/{teamId}", snapshot, signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> StopSharingTeamAsync(
        Guid teamId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"invitations/shared/team/{teamId}", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<bool>.Success(true)
            : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<SharedTeam>> GetSharedTeamAsync(
        Guid invitationId, CancellationToken cancellationToken = default) =>
        SendAsync<SharedTeam>(
            HttpMethod.Get, $"invitations/joined/{invitationId}/team", null, signedIn: true, cancellationToken);

    public Task<InvitationResult<SnapshotPublished>> PublishMatchAsync(
        Guid matchId, MatchSnapshot snapshot, CancellationToken cancellationToken = default) =>
        SendAsync<SnapshotPublished>(
            HttpMethod.Put, $"invitations/shared/match/{matchId}", snapshot, signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> StopSharingMatchAsync(
        Guid matchId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"invitations/shared/match/{matchId}", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<bool>.Success(true)
            : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public async Task<InvitationResult<string>> ExportAccountAsync(CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<JsonElement>(HttpMethod.Get, "account/export", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<string>.Success(result.Value.GetRawText())
            : InvitationResult<string>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<AccountDeleted>> DeleteAccountAsync(CancellationToken cancellationToken = default) =>
        SendAsync<AccountDeleted>(
            HttpMethod.Post, "account/delete", new DeleteAccountRequest(true), signedIn: true, cancellationToken);

    public Task<InvitationResult<PublicMatchPublished>> PublishPublicMatchAsync(
        Guid matchId, PublicMatch page, bool renew = false, CancellationToken cancellationToken = default) =>
        SendAsync<PublicMatchPublished>(
            HttpMethod.Put, $"public/match/{matchId}{(renew ? "?renew=true" : string.Empty)}", page, signedIn: true, cancellationToken);

    public Task<InvitationResult<PublicMatchStatus>> GetPublicMatchStatusAsync(
        Guid matchId, CancellationToken cancellationToken = default) =>
        SendAsync<PublicMatchStatus>(HttpMethod.Get, $"public/match/{matchId}", null, signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> StopPublicMatchAsync(Guid matchId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"public/match/{matchId}", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<bool>.Success(true)
            : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<SharedMatchView>> GetSharedMatchAsync(
        Guid invitationId, CancellationToken cancellationToken = default) =>
        SendAsync<SharedMatchView>(
            HttpMethod.Get, $"invitations/joined/{invitationId}/match", null, signedIn: true, cancellationToken);

    public Task<InvitationResult<MatchRsvp>> RespondAsync(
        Guid invitationId, RsvpAnswer answer, CancellationToken cancellationToken = default) =>
        SendAsync<MatchRsvp>(
            HttpMethod.Post,
            $"invitations/joined/{invitationId}/respond",
            new RespondRequest(answer),
            signedIn: true,
            cancellationToken);

    public async Task<InvitationResult<int>> PromoteNextAsync(
        Guid matchId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<PromotedResult>(
            HttpMethod.Post, $"invitations/shared/match/{matchId}/promote", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<int>.Success(result.Value!.Promoted)
            : InvitationResult<int>.Failure(result.Problem!.Value);
    }

    public async Task<InvitationResult<bool>> SetMemberRoleAsync(
        Guid teamId, Guid memberId, TeamRole role, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<SetRoleRequest>(
            HttpMethod.Put,
            $"invitations/team/{teamId}/members/{memberId}/role",
            new SetRoleRequest(role),
            signedIn: true,
            cancellationToken);
        return result.Succeeded
            ? InvitationResult<bool>.Success(true)
            : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<CreatedInvitation>> CreateMemberLinkAsync(
        Guid invitationId, int maxUses, int validityDays, CancellationToken cancellationToken = default) =>
        SendAsync<CreatedInvitation>(
            HttpMethod.Post,
            $"invitations/joined/{invitationId}/links",
            new CreateMemberLinkRequest(maxUses, validityDays),
            signedIn: true,
            cancellationToken);

    public Task<InvitationResult<NotificationList>> ListNotificationsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<NotificationList>(HttpMethod.Get, "notifications", null, signedIn: true, cancellationToken);

    public async Task<InvitationResult<int>> UnreadNotificationsAsync(CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<UnreadCount>(
            HttpMethod.Get, "notifications/unread", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<int>.Success(result.Value!.Unread)
            : InvitationResult<int>.Failure(result.Problem!.Value);
    }

    public Task<InvitationResult<NotificationList>> MarkNotificationsReadAsync(
        IReadOnlyList<Guid>? ids, CancellationToken cancellationToken = default) =>
        SendAsync<NotificationList>(
            HttpMethod.Post, "notifications/read", new MarkReadRequest(ids), signedIn: true, cancellationToken);

    public async Task<InvitationResult<bool>> LeaveAsync(Guid invitationId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<object>(
            HttpMethod.Delete, $"invitations/joined/{invitationId}", null, signedIn: true, cancellationToken);
        return result.Succeeded
            ? InvitationResult<bool>.Success(true)
            : InvitationResult<bool>.Failure(result.Problem!.Value);
    }

    private async Task<InvitationResult<T>> SendAsync<T>(
        HttpMethod method, string path, object? body, bool signedIn, CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            return InvitationResult<T>.Failure(InvitationProblem.Unavailable);
        }

        string? token = null;
        if (signedIn)
        {
            token = await _account.GetAccessTokenAsync();
            if (token is null)
            {
                return InvitationResult<T>.Failure(InvitationProblem.Unauthorized);
            }
        }

        try
        {
            using var message = new HttpRequestMessage(method, _options.Endpoint(path));
            if (body is not null)
            {
                message.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
            }

            if (token is not null)
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await _http.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return InvitationResult<T>.Failure(await ProblemOfAsync(response, cancellationToken));
            }

            if (typeof(T) == typeof(object))
            {
                return InvitationResult<T>.Success(default!);
            }

            var parsed = JsonSerializer.Deserialize<T>(
                await response.Content.ReadAsStringAsync(cancellationToken), Json);
            return parsed is null
                ? InvitationResult<T>.Failure(InvitationProblem.Server)
                : InvitationResult<T>.Success(parsed);
        }
        catch (HttpRequestException)
        {
            return InvitationResult<T>.Failure(InvitationProblem.Offline);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Délai dépassé : le serveur gratuit met du temps à se réveiller.
            return InvitationResult<T>.Failure(InvitationProblem.Offline);
        }
        catch (JsonException)
        {
            return InvitationResult<T>.Failure(InvitationProblem.Server);
        }
    }

    // Le serveur répond un « problem details » dont « code » dit pourquoi ; sans lui, le code HTTP décide.
    private static async Task<InvitationProblem> ProblemOfAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string? code = null;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("code", out var property))
            {
                code = property.GetString();
            }
        }
        catch (JsonException)
        {
            // Pas de corps lisible : le code HTTP suffit.
        }

        return code switch
        {
            "revoked" => InvitationProblem.Revoked,
            "expired" => InvitationProblem.Expired,
            "full" => InvitationProblem.Full,
            "own" => InvitationProblem.Own,
            "too_many" => InvitationProblem.TooMany,
            "invalid" => InvitationProblem.Invalid,
            "not_found" => InvitationProblem.NotFound,
            "not_published" => InvitationProblem.NotPublished,
            "locked" => InvitationProblem.Locked,
            "closed" => InvitationProblem.Closed,
            "forbidden" => InvitationProblem.Forbidden,
            "conflict" => InvitationProblem.Conflict,
            "reauth_required" => InvitationProblem.ReauthRequired,
            _ => response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => InvitationProblem.Unauthorized,
                HttpStatusCode.NotFound => InvitationProblem.NotFound,
                HttpStatusCode.Gone => InvitationProblem.Expired,
                HttpStatusCode.TooManyRequests => InvitationProblem.TooMany,
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => InvitationProblem.Invalid,
                HttpStatusCode.ServiceUnavailable => InvitationProblem.Unavailable,
                _ => InvitationProblem.Server,
            },
        };
    }
}
