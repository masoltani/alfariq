using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-031 : les notifications créées par les invitations, les réponses et les changements de match.</summary>
public class NotificationServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Kickoff = new(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

    private readonly InMemoryInvitationStore _store = new();
    private readonly InMemoryNotificationStore _notifications = new();
    private readonly MovingClock _clock = new(Start);
    private readonly InvitationService _service;
    private readonly NotificationService _reader;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _matchId = Guid.NewGuid();

    public NotificationServiceTests()
    {
        _service = new InvitationService(_store, _clock, _notifications);
        _reader = new NotificationService(_notifications, _clock);
    }

    private static MatchSnapshot Match(
        MatchStatus status = MatchStatus.Planned, DateTimeOffset? at = null, string location = "Stade", MaybeAction action = MaybeAction.Remind) =>
        new(at ?? Kickoff, 60, SportCatalog.FootballCode, 2, true, location, status, ["Karim"], 24, action, true);

    private Task PublishAsync(MatchSnapshot match) =>
        _service.PublishMatchAsync(_organizer, _matchId, match, CancellationToken.None);

    private async Task<(Guid User, Guid Invitation)> JoinAsync(string name)
    {
        var created = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Match, _matchId, "Match du jeudi", Kickoff, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();
        var accepted = await _service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);
        return (user, accepted.Joined.InvitationId);
    }

    private Task RespondAsync(Guid user, Guid invitation, RsvpAnswer answer) =>
        _service.RespondAsync(user, invitation, new RespondRequest(answer), CancellationToken.None);

    private Task<NotificationList> ListAsync(Guid user) => _reader.ListAsync(user, CancellationToken.None);

    [Fact]
    public async Task The_organizer_is_told_when_someone_joins_and_when_a_guest_answers()
    {
        // Arrange
        await PublishAsync(Match());

        // Act
        var guest = await JoinAsync("Sami");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await RespondAsync(guest.User, guest.Invitation, RsvpAnswer.Yes);
        var list = await ListAsync(_organizer);

        // Assert
        list.Unread.Should().Be(2);
        list.Items.Select(item => item.Type).Should().Equal(NotificationType.RsvpAnswered, NotificationType.MemberJoined);
        list.Items[0].Actor.Should().Be("Sami");
        list.Items[0].Response.Should().Be(RsvpResponse.Yes);
        list.Items[0].Title.Should().Be("Match du jeudi");
        list.Items[0].InvitationId.Should().BeNull();
    }

    [Fact]
    public async Task Joining_again_by_the_same_link_does_not_notify_twice()
    {
        // Arrange
        await PublishAsync(Match());
        var created = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Match, _matchId, "Match", Kickoff, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();

        // Act
        await _service.AcceptAsync(user, new AcceptInvitationRequest(token, "Sami"), CancellationToken.None);
        await _service.AcceptAsync(user, new AcceptInvitationRequest(token, "Sami"), CancellationToken.None);

        // Assert
        (await ListAsync(_organizer)).Items.Should().ContainSingle();
    }

    [Fact]
    public async Task A_guest_promoted_from_the_waiting_list_is_told_and_led_to_the_match()
    {
        // Arrange
        await PublishAsync(Match());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);

        // Act
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Withdraw);
        await _service.SharedMatchAsync(second.User, second.Invitation, CancellationToken.None);
        var list = await ListAsync(second.User);

        // Assert
        var promoted = list.Items.Should().ContainSingle().Subject;
        promoted.Type.Should().Be(NotificationType.Promoted);
        promoted.InvitationId.Should().Be(second.Invitation);
        NotificationRules.Route(promoted).Should().Be($"adhesions/match/{second.Invitation}");
    }

    [Fact]
    public async Task A_late_maybe_removed_automatically_is_told()
    {
        // Arrange
        await PublishAsync(Match(action: MaybeAction.Remove));
        var guest = await JoinAsync("Sami");
        await RespondAsync(guest.User, guest.Invitation, RsvpAnswer.Maybe);
        _clock.Advance(Kickoff - Start - TimeSpan.FromHours(2));

        // Act
        await _service.SharedMatchAsync(guest.User, guest.Invitation, CancellationToken.None);
        var list = await ListAsync(guest.User);

        // Assert
        list.Items.Should().ContainSingle().Which.Type.Should().Be(NotificationType.MaybeRemoved);
    }

    [Fact]
    public async Task A_new_date_or_place_tells_every_member_once()
    {
        // Arrange
        await PublishAsync(Match());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");

        // Act
        await PublishAsync(Match(at: Kickoff.AddHours(1)));
        await PublishAsync(Match(at: Kickoff.AddHours(1)));
        var firstList = await ListAsync(first.User);
        var secondList = await ListAsync(second.User);

        // Assert
        firstList.Items.Should().ContainSingle().Which.Type.Should().Be(NotificationType.MatchChanged);
        secondList.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task A_cancelled_match_tells_members_it_is_cancelled_and_nothing_else()
    {
        // Arrange
        await PublishAsync(Match());
        var guest = await JoinAsync("Sami");

        // Act
        await PublishAsync(Match(status: MatchStatus.Cancelled, at: Kickoff.AddHours(1)));
        var list = await ListAsync(guest.User);

        // Assert
        list.Items.Should().ContainSingle().Which.Type.Should().Be(NotificationType.MatchCancelled);
    }

    [Fact]
    public async Task The_first_publication_notifies_nobody()
    {
        // Arrange
        var guest = await JoinAsync("Sami");

        // Act
        await PublishAsync(Match());

        // Assert
        (await ListAsync(guest.User)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Marking_as_read_lowers_the_unread_count_and_ignores_other_accounts()
    {
        // Arrange
        await PublishAsync(Match());
        var guest = await JoinAsync("Sami");
        await RespondAsync(guest.User, guest.Invitation, RsvpAnswer.Yes);
        var mine = (await ListAsync(_organizer)).Items;

        // Act
        var stranger = await _reader.MarkReadAsync(Guid.NewGuid(), new MarkReadRequest(mine.Select(item => item.Id).ToList()), CancellationToken.None);
        var after = await _reader.MarkReadAsync(_organizer, new MarkReadRequest([mine[0].Id]), CancellationToken.None);

        // Assert
        stranger.Unread.Should().Be(0);
        (await _reader.UnreadAsync(_organizer, CancellationToken.None)).Should().Be(1);
        after.Items.Single(item => item.Id == mine[0].Id).IsRead.Should().BeTrue();
        (await _reader.MarkReadAsync(_organizer, new MarkReadRequest(null), CancellationToken.None)).Unread.Should().Be(0);
    }

    [Fact]
    public async Task Old_notifications_disappear_and_only_the_latest_are_kept()
    {
        // Arrange
        await PublishAsync(Match());
        await JoinAsync("Sami");
        _clock.Advance(TimeSpan.FromDays(NotificationRules.KeptDays + 1));

        // Act
        var list = await ListAsync(_organizer);

        // Assert
        list.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task An_empty_or_oversized_read_request_is_refused()
    {
        // Arrange
        var tooMany = Enumerable.Range(0, NotificationRules.MaxKept + 1).Select(_ => Guid.NewGuid()).ToList();

        // Act
        var empty = () => _reader.MarkReadAsync(_organizer, new MarkReadRequest([Guid.Empty]), CancellationToken.None);
        var big = () => _reader.MarkReadAsync(_organizer, new MarkReadRequest(tooMany), CancellationToken.None);

        // Assert
        (await empty.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("invalid");
        (await big.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("invalid");
    }

    private sealed class MovingClock : TimeProvider
    {
        private DateTimeOffset _now;

        public MovingClock(DateTimeOffset now) => _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
