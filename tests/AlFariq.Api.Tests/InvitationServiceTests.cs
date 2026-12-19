using AlFariq.Domain;
using AlFariq.Infrastructure;
using AutoFixture;

namespace AlFariq.Api.Tests;

/// <summary>US-026 : les liens d'invitation côté serveur.</summary>
public class InvitationServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly InMemoryInvitationStore _store = new();
    private readonly MovingClock _clock = new(Start);
    private readonly InvitationService _service;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();

    public InvitationServiceTests() => _service = new InvitationService(_store, _clock);

    private CreateInvitationRequest TeamLink(int places = 3, int days = 7) =>
        new(InvitationTarget.Team, _teamId, "Les Aigles", null, null, places, days);

    private static string TokenOf(CreatedInvitation created) => created.Link[(created.Link.LastIndexOf('/') + 1)..];

    private Task<CreatedInvitation> CreateAsync(CreateInvitationRequest request, Guid? owner = null) =>
        _service.CreateAsync(owner ?? _organizer, request, LinkBase, CancellationToken.None);

    private Task<AcceptedInvitation> AcceptAsync(string token, Guid user, string name = "Sami") =>
        _service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);

    [Fact]
    public async Task A_link_is_created_with_a_shareable_address_and_the_server_keeps_only_a_hash()
    {
        // Arrange
        var request = TeamLink();

        // Act
        var created = await CreateAsync(request);

        // Assert
        var token = TokenOf(created);
        created.Link.Should().Be($"{LinkBase}/i/{token}");
        InvitationRules.LooksLikeToken(token).Should().BeTrue();
        created.Invitation.Status.Should().Be(InvitationStatus.Active);
        created.Invitation.ExpiresAt.Should().Be(Start.AddDays(7));
        var stored = _store.Links.Should().ContainSingle().Subject;
        stored.TokenHash.Should().Be(InvitationRules.HashToken(token)).And.NotBe(token);
        stored.OwnerId.Should().Be(_organizer);
    }

    [Fact]
    public async Task A_trailing_slash_in_the_base_address_does_not_double_up()
    {
        // Arrange
        var request = TeamLink();

        // Act
        var created = await _service.CreateAsync(_organizer, request, LinkBase + "/", CancellationToken.None);

        // Assert
        created.Link.Should().StartWith($"{LinkBase}/i/");
    }

    [Theory]
    [InlineData("", 3, 7)]
    [InlineData("Les Aigles", 0, 7)]
    [InlineData("Les Aigles", 201, 7)]
    [InlineData("Les Aigles", 3, 0)]
    [InlineData("Les Aigles", 3, 31)]
    public async Task An_invalid_request_is_refused(string title, int places, int days)
    {
        // Arrange
        var request = new CreateInvitationRequest(InvitationTarget.Team, _teamId, title, null, null, places, days);

        // Act
        var create = () => CreateAsync(request);

        // Assert
        var error = (await create.Should().ThrowAsync<InvitationRequestException>()).Which;
        error.Status.Should().Be(400);
        error.Code.Should().Be("invalid");
        _store.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task A_team_link_cannot_carry_a_date_and_a_match_link_can()
    {
        // Arrange
        var team = TeamLink() with { StartsAt = Start };
        var match = new CreateInvitationRequest(
            InvitationTarget.Match, Guid.NewGuid(), "Match du jeudi", Start.AddDays(2), "Stade Nord", 10, 3);

        // Act
        var refused = () => CreateAsync(team);
        var created = await CreateAsync(match);

        // Assert
        await refused.Should().ThrowAsync<InvitationRequestException>();
        created.Invitation.StartsAt.Should().Be(Start.AddDays(2));
        created.Invitation.Location.Should().Be("Stade Nord");
    }

    [Fact]
    public async Task Too_many_active_links_for_the_same_team_are_refused_until_one_is_revoked()
    {
        // Arrange
        InvitationInfo? last = null;
        for (var i = 0; i < InvitationService.MaxActiveLinks; i++)
        {
            last = (await CreateAsync(TeamLink())).Invitation;
        }

        // Act
        var tooMany = () => CreateAsync(TeamLink());
        await _service.RevokeAsync(_organizer, last!.Id, CancellationToken.None);
        var afterRevoke = await CreateAsync(TeamLink());

        // Assert
        (await tooMany.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("too_many");
        afterRevoke.Invitation.Status.Should().Be(InvitationStatus.Active);
    }

    [Fact]
    public async Task Someone_joining_takes_a_place_and_the_organizer_sees_who()
    {
        // Arrange
        var created = await CreateAsync(TeamLink(places: 3));
        var user = Guid.NewGuid();

        // Act
        var accepted = await AcceptAsync(TokenOf(created), user, "  Sami   B  ");
        var list = await _service.ListAsync(_organizer, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        accepted.AlreadyMember.Should().BeFalse();
        accepted.Joined.Role.Should().Be(TeamRole.Player);
        accepted.Joined.TargetId.Should().Be(_teamId);
        accepted.Joined.Title.Should().Be("Les Aigles");
        list.Invitations.Should().ContainSingle().Which.Uses.Should().Be(1);
        list.Members.Should().ContainSingle().Which.DisplayName.Should().Be("Sami B");
    }

    [Fact]
    public async Task Joining_a_match_gives_no_team_role()
    {
        // Arrange
        var match = new CreateInvitationRequest(InvitationTarget.Match, Guid.NewGuid(), "Jeudi", Start, null, 4, 2);
        var created = await CreateAsync(match);

        // Act
        var accepted = await AcceptAsync(TokenOf(created), Guid.NewGuid());

        // Assert
        accepted.Joined.Target.Should().Be(InvitationTarget.Match);
        accepted.Joined.Role.Should().BeNull();
    }

    [Fact]
    public async Task Using_the_same_link_twice_does_not_take_a_second_place()
    {
        // Arrange
        var created = await CreateAsync(TeamLink(places: 2));
        var user = Guid.NewGuid();
        await AcceptAsync(TokenOf(created), user);

        // Act
        var again = await AcceptAsync(TokenOf(created), user);

        // Assert
        again.AlreadyMember.Should().BeTrue();
        _store.Links.Single().Uses.Should().Be(1);
    }

    [Fact]
    public async Task A_link_cannot_be_used_beyond_its_places()
    {
        // Arrange
        var created = await CreateAsync(TeamLink(places: 2));
        await AcceptAsync(TokenOf(created), Guid.NewGuid());
        await AcceptAsync(TokenOf(created), Guid.NewGuid());

        // Act
        var third = () => AcceptAsync(TokenOf(created), Guid.NewGuid());
        var preview = await _service.PreviewAsync(TokenOf(created), CancellationToken.None);

        // Assert
        (await third.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("full");
        preview!.Status.Should().Be(InvitationStatus.Full);
        preview.PlacesLeft.Should().Be(0);
    }

    [Fact]
    public async Task People_arriving_together_never_take_more_places_than_there_are()
    {
        // Arrange
        var created = await CreateAsync(TeamLink(places: 3));
        var users = Enumerable.Range(0, 25).Select(_ => Guid.NewGuid()).ToList();

        // Act
        var results = await Task.WhenAll(users.Select(user => Task.Run(async () =>
        {
            try
            {
                await AcceptAsync(TokenOf(created), user);
                return true;
            }
            catch (InvitationRequestException)
            {
                return false;
            }
        })));

        // Assert
        results.Count(joined => joined).Should().Be(3);
        _store.Links.Single().Uses.Should().Be(3);
    }

    [Fact]
    public async Task An_expired_link_refuses_newcomers_and_the_preview_says_so()
    {
        // Arrange
        var created = await CreateAsync(TeamLink(days: 2));
        _clock.Advance(TimeSpan.FromDays(2));

        // Act
        var join = () => AcceptAsync(TokenOf(created), Guid.NewGuid());
        var preview = await _service.PreviewAsync(TokenOf(created), CancellationToken.None);

        // Assert
        (await join.Should().ThrowAsync<InvitationRequestException>()).Which.Status.Should().Be(410);
        preview!.Status.Should().Be(InvitationStatus.Expired);
    }

    [Fact]
    public async Task A_revoked_link_stops_working_at_once_but_keeps_those_who_already_joined()
    {
        // Arrange
        var created = await CreateAsync(TeamLink());
        var early = Guid.NewGuid();
        await AcceptAsync(TokenOf(created), early);

        // Act
        var revoked = await _service.RevokeAsync(_organizer, created.Invitation.Id, CancellationToken.None);
        var late = () => AcceptAsync(TokenOf(created), Guid.NewGuid());
        var list = await _service.ListAsync(_organizer, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        revoked.Should().BeTrue();
        (await late.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("revoked");
        list.Invitations.Single().Status.Should().Be(InvitationStatus.Revoked);
        list.Members.Should().ContainSingle();
    }

    [Fact]
    public async Task Only_the_owner_can_revoke_or_list_a_link()
    {
        // Arrange
        var created = await CreateAsync(TeamLink());
        var stranger = Guid.NewGuid();

        // Act
        var revoked = await _service.RevokeAsync(stranger, created.Invitation.Id, CancellationToken.None);
        var list = await _service.ListAsync(stranger, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        revoked.Should().BeFalse();
        list.Invitations.Should().BeEmpty();
        _store.Links.Single().RevokedAt.Should().BeNull();
    }

    [Fact]
    public async Task The_organizer_does_not_join_their_own_link()
    {
        // Arrange
        var created = await CreateAsync(TeamLink());

        // Act
        var join = () => AcceptAsync(TokenOf(created), _organizer);

        // Assert
        (await join.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("own");
        _store.Links.Single().Uses.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("trop-court")]
    [InlineData("a b c d e f g h i j k l m n o p q r s t u v w x y z")]
    public async Task A_token_with_the_wrong_shape_is_unknown_without_touching_the_store(string? token)
    {
        // Arrange
        await CreateAsync(TeamLink());

        // Act
        var preview = await _service.PreviewAsync(token, CancellationToken.None);
        var join = () => _service.AcceptAsync(
            Guid.NewGuid(), new AcceptInvitationRequest(token!, "Sami"), CancellationToken.None);

        // Assert
        preview.Should().BeNull();
        (await join.Should().ThrowAsync<InvitationRequestException>()).Which.Status.Should().Be(404);
    }

    [Fact]
    public async Task A_well_formed_but_unknown_token_is_not_found()
    {
        // Arrange
        var unknown = InvitationRules.NewToken();

        // Act
        var preview = await _service.PreviewAsync(unknown, CancellationToken.None);

        // Assert
        preview.Should().BeNull();
    }

    [Fact]
    public async Task The_preview_shows_what_the_organizer_gave_and_the_places_left()
    {
        // Arrange
        var match = new CreateInvitationRequest(
            InvitationTarget.Match, Guid.NewGuid(), "Jeudi soir", Start.AddDays(1), "Stade Nord", 5, 4);
        var created = await CreateAsync(match);
        await AcceptAsync(TokenOf(created), Guid.NewGuid());

        // Act
        var preview = await _service.PreviewAsync(TokenOf(created), CancellationToken.None);

        // Assert
        preview.Should().NotBeNull();
        preview!.Title.Should().Be("Jeudi soir");
        preview.Location.Should().Be("Stade Nord");
        preview.PlacesLeft.Should().Be(4);
        preview.ExpiresAt.Should().Be(Start.AddDays(4));
        preview.Status.Should().Be(InvitationStatus.Active);
    }

    [Fact]
    public async Task What_I_joined_is_listed_most_recent_first()
    {
        // Arrange
        var user = Guid.NewGuid();
        var first = await CreateAsync(TeamLink());
        var second = await CreateAsync(
            new CreateInvitationRequest(InvitationTarget.Match, Guid.NewGuid(), "Jeudi", Start, null, 4, 2));
        await AcceptAsync(TokenOf(first), user);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await AcceptAsync(TokenOf(second), user);

        // Act
        var joined = await _service.JoinedAsync(user, CancellationToken.None);

        // Assert
        joined.Items.Select(item => item.Target).Should().Equal(InvitationTarget.Match, InvitationTarget.Team);
    }

    [Fact]
    public async Task A_name_that_is_empty_or_too_long_is_cleaned()
    {
        // Arrange
        var created = await CreateAsync(TeamLink());
        var longName = _fixture.Create<string>() + new string('x', 100);

        // Act
        await AcceptAsync(TokenOf(created), Guid.NewGuid(), "   ");
        await AcceptAsync(TokenOf(created), Guid.NewGuid(), longName);

        // Assert
        var members = (await _service.ListAsync(_organizer, InvitationTarget.Team, _teamId, CancellationToken.None))
            .Members;
        members.Select(member => member.DisplayName.Length).Should().OnlyContain(
            length => length > 0 && length <= InvitationRules.MaxDisplayNameLength);
    }

    private sealed class MovingClock : TimeProvider
    {
        private DateTimeOffset _now;

        public MovingClock(DateTimeOffset now) => _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
