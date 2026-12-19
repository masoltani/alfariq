using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-026 : les invitations de bout en bout, de la création du lien à l'adhésion.</summary>
public sealed class InvitationEndpointTests : IClassFixture<SyncApiFactory>
{
    private readonly HttpClient _client;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();

    public InvitationEndpointTests(SyncApiFactory factory) => _client = factory.CreateClient();

    private HttpRequestMessage Request(HttpMethod method, string url, Guid? user, object? body = null)
    {
        var message = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            message.Content = JsonContent.Create(body);
        }

        if (user is { } id)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SyncApiFactory.Token(id));
        }

        return message;
    }

    private async Task<CreatedInvitation> CreateTeamLinkAsync(int places = 3)
    {
        using var message = Request(
            HttpMethod.Post,
            "/invitations",
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, places, 7));
        using var response = await _client.SendAsync(message);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<CreatedInvitation>())!;
    }

    private static string TokenOf(CreatedInvitation created) => created.Link[(created.Link.LastIndexOf('/') + 1)..];

    private async Task<HttpResponseMessage> AcceptAsync(string token, Guid user)
    {
        using var message = Request(
            HttpMethod.Post, "/invitations/accept", user, new AcceptInvitationRequest(token, "Sami"));
        return await _client.SendAsync(message);
    }

    [Fact]
    public async Task Creating_a_link_needs_an_account()
    {
        // Arrange
        using var message = Request(
            HttpMethod.Post,
            "/invitations",
            user: null,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, 3, 7));

        // Act
        using var response = await _client.SendAsync(message);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_link_is_shared_previewed_without_an_account_then_joined_with_one()
    {
        // Arrange
        var created = await CreateTeamLinkAsync();
        var token = TokenOf(created);
        var guest = Guid.NewGuid();

        // Act
        using var previewResponse = await _client.PostAsJsonAsync("/invitations/preview", new InvitationTokenRequest(token));
        using var joinResponse = await AcceptAsync(token, guest);
        using var listMessage = Request(HttpMethod.Get, $"/invitations?target=Team&targetId={_teamId}", _organizer);
        using var listResponse = await _client.SendAsync(listMessage);
        using var joinedMessage = Request(HttpMethod.Get, "/invitations/joined", guest);
        using var joinedResponse = await _client.SendAsync(joinedMessage);

        // Assert
        created.Link.Should().StartWith($"{SyncApiFactory.InvitationPublicUrl}/i/");
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await previewResponse.Content.ReadFromJsonAsync<InvitationPreview>())!.Title.Should().Be("Les Aigles");
        joinResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await joinResponse.Content.ReadFromJsonAsync<AcceptedInvitation>())!.Joined.Role.Should().Be(TeamRole.Player);
        var list = (await listResponse.Content.ReadFromJsonAsync<InvitationList>())!;
        list.Members.Should().ContainSingle().Which.DisplayName.Should().Be("Sami");
        (await joinedResponse.Content.ReadFromJsonAsync<JoinedList>())!.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task The_share_page_has_open_graph_tags_and_sends_people_to_the_app()
    {
        // Arrange
        var created = await CreateTeamLinkAsync();
        var token = TokenOf(created);

        // Act
        using var response = await _client.GetAsync($"/i/{token}");
        var html = await response.Content.ReadAsStringAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        response.Headers.GetValues("X-Robots-Tag").Should().Contain("noindex, nofollow");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        html.Should().Contain("og:title").And.Contain("Les Aigles");
        html.Should().Contain($"{SyncApiFactory.InvitationAppUrl}/invitation/{token}");
    }

    [Fact]
    public async Task An_unknown_link_page_is_a_not_found_that_reveals_nothing()
    {
        // Arrange
        var token = InvitationRules.NewToken();

        // Act
        using var response = await _client.GetAsync($"/i/{token}");
        using var preview = await _client.PostAsJsonAsync("/invitations/preview", new InvitationTokenRequest(token));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        preview.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("og:title");
    }

    [Fact]
    public async Task A_full_link_answers_with_a_code_the_app_can_show()
    {
        // Arrange
        var created = await CreateTeamLinkAsync(places: 1);
        using var first = await AcceptAsync(TokenOf(created), Guid.NewGuid());

        // Act
        using var second = await AcceptAsync(TokenOf(created), Guid.NewGuid());

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().Should().Be("full");
    }

    [Fact]
    public async Task A_revoked_link_answers_gone()
    {
        // Arrange
        var created = await CreateTeamLinkAsync();
        using var revoke = Request(HttpMethod.Delete, $"/invitations/{created.Invitation.Id}", _organizer);
        using var revoked = await _client.SendAsync(revoke);

        // Act
        using var response = await AcceptAsync(TokenOf(created), Guid.NewGuid());

        // Assert
        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.StatusCode.Should().Be(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task Someone_else_cannot_revoke_my_link()
    {
        // Arrange
        var created = await CreateTeamLinkAsync();
        using var revoke = Request(HttpMethod.Delete, $"/invitations/{created.Invitation.Id}", Guid.NewGuid());

        // Act
        using var response = await _client.SendAsync(revoke);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_invalid_request_is_a_bad_request()
    {
        // Arrange
        using var message = Request(
            HttpMethod.Post,
            "/invitations",
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "", null, null, 3, 7));

        // Act
        using var response = await _client.SendAsync(message);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
