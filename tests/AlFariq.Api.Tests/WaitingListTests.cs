using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-029 : liste d'attente quand le match est complet, rang et promotion.</summary>
public class WaitingListTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Kickoff = new(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

    private readonly InMemoryInvitationStore _store = new();
    private readonly MovingClock _clock = new(Start);
    private readonly InvitationService _service;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _matchId = Guid.NewGuid();

    public WaitingListTests() => _service = new InvitationService(_store, _clock);

    // Une seule équipe de 2 : l'organisateur a inscrit Karim, il reste donc une place pour les invités.
    private static MatchSnapshot OneFreePlace(bool autoPromote = true) => new(
        Kickoff, 60, SportCatalog.FootballCode, 2, true, "Stade", MatchStatus.Planned, ["Karim"],
        24, MaybeAction.Remind, true, autoPromote);

    private Task PublishAsync(MatchSnapshot match) =>
        _service.PublishMatchAsync(_organizer, _matchId, match, CancellationToken.None);

    private async Task<(Guid User, Guid Invitation)> JoinAsync(string name)
    {
        var created = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Match, _matchId, "Match", Kickoff, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();
        var accepted = await _service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);
        return (user, accepted.Joined.InvitationId);
    }

    private async Task<MatchRsvp> RespondAsync(Guid user, Guid invitation, RsvpAnswer answer)
    {
        var rsvp = await _service.RespondAsync(user, invitation, new RespondRequest(answer), CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(1));
        return rsvp;
    }

    [Fact]
    public async Task A_yes_beyond_the_free_places_goes_on_the_waiting_list_with_a_rank()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        var third = await JoinAsync("Yacine");

        // Act
        var firstRsvp = await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        var secondRsvp = await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);
        var thirdRsvp = await RespondAsync(third.User, third.Invitation, RsvpAnswer.Yes);

        // Assert
        firstRsvp.MyResponse.Should().Be(RsvpResponse.Yes);
        firstRsvp.WaitingRank.Should().BeNull();
        secondRsvp.MyResponse.Should().Be(RsvpResponse.Waiting);
        secondRsvp.WaitingRank.Should().Be(1);
        thirdRsvp.MyResponse.Should().Be(RsvpResponse.Waiting);
        thirdRsvp.WaitingRank.Should().Be(2);
        thirdRsvp.Yes.Should().Be(1);
        thirdRsvp.Waiting.Should().Be(2);
    }

    [Fact]
    public async Task When_a_place_is_freed_the_first_in_line_takes_it_automatically()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        var third = await JoinAsync("Yacine");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);
        await RespondAsync(third.User, third.Invitation, RsvpAnswer.Yes);

        // Act
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Withdraw);
        var secondSees = await _service.SharedMatchAsync(second.User, second.Invitation, CancellationToken.None);
        var thirdSees = await _service.SharedMatchAsync(third.User, third.Invitation, CancellationToken.None);

        // Assert
        secondSees.Rsvp!.MyResponse.Should().Be(RsvpResponse.Yes);
        thirdSees.Rsvp!.MyResponse.Should().Be(RsvpResponse.Waiting);
        thirdSees.Rsvp.WaitingRank.Should().Be(1);
    }

    [Fact]
    public async Task Without_automatic_promotion_the_place_stays_free_until_the_organizer_lets_someone_in()
    {
        // Arrange
        await PublishAsync(OneFreePlace(autoPromote: false));
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Withdraw);

        // Act
        var before = await _service.SharedMatchAsync(second.User, second.Invitation, CancellationToken.None);
        var promoted = await _service.PromoteNextAsync(_organizer, _matchId, CancellationToken.None);
        var after = await _service.SharedMatchAsync(second.User, second.Invitation, CancellationToken.None);

        // Assert
        before.Rsvp!.MyResponse.Should().Be(RsvpResponse.Waiting);
        promoted.Should().Be(1);
        after.Rsvp!.MyResponse.Should().Be(RsvpResponse.Yes);
    }

    [Fact]
    public async Task Manual_promotion_does_nothing_when_the_match_is_still_full()
    {
        // Arrange
        await PublishAsync(OneFreePlace(autoPromote: false));
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);

        // Act
        var promoted = await _service.PromoteNextAsync(_organizer, _matchId, CancellationToken.None);

        // Assert
        promoted.Should().Be(0);
    }

    [Fact]
    public async Task Promotion_of_an_unpublished_match_is_refused()
    {
        // Arrange

        // Act
        var promote = () => _service.PromoteNextAsync(_organizer, Guid.NewGuid(), CancellationToken.None);

        // Assert
        (await promote.Should().ThrowAsync<InvitationRequestException>()).Which.Code.Should().Be("not_published");
    }

    [Fact]
    public async Task More_places_published_later_let_the_waiting_in()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);

        // Act
        await PublishAsync(OneFreePlace() with { Players = [] });
        var seen = await _service.SharedMatchAsync(second.User, second.Invitation, CancellationToken.None);

        // Assert
        seen.Rsvp!.MyResponse.Should().Be(RsvpResponse.Yes);
    }

    [Fact]
    public async Task Someone_waiting_can_withdraw_and_the_next_moves_up()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        var third = await JoinAsync("Yacine");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);
        await RespondAsync(third.User, third.Invitation, RsvpAnswer.Yes);

        // Act
        var withdrawn = await RespondAsync(second.User, second.Invitation, RsvpAnswer.Withdraw);
        var thirdSees = await _service.SharedMatchAsync(third.User, third.Invitation, CancellationToken.None);

        // Assert
        withdrawn.MyResponse.Should().Be(RsvpResponse.Withdrawn);
        thirdSees.Rsvp!.WaitingRank.Should().Be(1);
    }

    [Fact]
    public async Task A_confirmed_maybe_goes_on_the_waiting_list_when_the_match_filled_up()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Maybe);
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);

        // Act
        var rsvp = await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);

        // Assert
        rsvp.MyResponse.Should().Be(RsvpResponse.Waiting);
        rsvp.WaitingRank.Should().Be(1);
    }

    [Fact]
    public async Task The_organizer_sees_the_rank_of_each_waiting_guest()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var first = await JoinAsync("Sami");
        var second = await JoinAsync("Nour");
        await RespondAsync(first.User, first.Invitation, RsvpAnswer.Yes);
        await RespondAsync(second.User, second.Invitation, RsvpAnswer.Yes);

        // Act
        var list = await _service.ListAsync(_organizer, InvitationTarget.Match, _matchId, CancellationToken.None);

        // Assert
        list.Members.Single(member => member.DisplayName == "Nour").Response.Should().Be(RsvpResponse.Waiting);
        list.Members.Single(member => member.DisplayName == "Nour").WaitingRank.Should().Be(1);
        list.Members.Single(member => member.DisplayName == "Sami").WaitingRank.Should().BeNull();
    }

    [Fact]
    public async Task A_guest_linked_to_a_registered_player_does_not_take_a_second_place()
    {
        // Arrange
        var linked = await JoinAsync("Karim");
        var other = await JoinAsync("Nour");
        await PublishAsync(OneFreePlace() with { LinkedAccounts = [linked.User] });

        // Act
        var linkedRsvp = await RespondAsync(linked.User, linked.Invitation, RsvpAnswer.Yes);
        var otherRsvp = await RespondAsync(other.User, other.Invitation, RsvpAnswer.Yes);

        // Assert
        linkedRsvp.MyResponse.Should().Be(RsvpResponse.Yes);
        linkedRsvp.Yes.Should().Be(0);
        otherRsvp.MyResponse.Should().Be(RsvpResponse.Yes);
        otherRsvp.Yes.Should().Be(1);
    }

    [Fact]
    public async Task The_organizer_sees_the_account_of_each_member_to_link_it_to_a_player()
    {
        // Arrange
        await PublishAsync(OneFreePlace());
        var guest = await JoinAsync("Sami");

        // Act
        var list = await _service.ListAsync(_organizer, InvitationTarget.Match, _matchId, CancellationToken.None);

        // Assert
        list.Members.Single().AccountId.Should().Be(guest.User);
    }

    private sealed class MovingClock : TimeProvider
    {
        private DateTimeOffset _now;

        public MovingClock(DateTimeOffset now) => _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
