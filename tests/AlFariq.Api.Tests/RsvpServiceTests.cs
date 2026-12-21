using AlFariq.Domain;
using AutoFixture;

namespace AlFariq.Api.Tests;

/// <summary>US-027 : les réponses des invités à un match, côté serveur.</summary>
public class RsvpServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Kickoff = new(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly InMemoryInvitationStore _store = new();
    private readonly MovingClock _clock = new(Start);
    private readonly InvitationService _service;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly Guid _matchId = Guid.NewGuid();

    public RsvpServiceTests() => _service = new InvitationService(_store, _clock);

    private static MatchSnapshot Match(
        MaybeAction action = MaybeAction.Remind, int hours = 24, bool show = false, MatchStatus status = MatchStatus.Planned) =>
        new(Kickoff, 60, SportCatalog.FootballCode, 5, false, "Stade", status, ["Karim"], hours, action, show);

    private Task PublishAsync(MatchSnapshot match) =>
        _service.PublishMatchAsync(_organizer, _matchId, match, CancellationToken.None);

    private async Task<(Guid User, Guid Invitation, string Token)> JoinAsync(string name = "Sami")
    {
        var created = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Match, _matchId, "Match", Kickoff, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();
        var accepted = await _service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);
        return (user, accepted.Joined.InvitationId, token);
    }

    private Task<MatchRsvp> RespondAsync(Guid user, Guid invitation, RsvpAnswer answer) =>
        _service.RespondAsync(user, invitation, new RespondRequest(answer), CancellationToken.None);

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    [Fact]
    public async Task A_guest_answers_yes_and_the_counts_follow()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();

        // Act
        var rsvp = await RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Assert
        rsvp.MyResponse.Should().Be(RsvpResponse.Yes);
        rsvp.Yes.Should().Be(1);
        rsvp.Maybe.Should().Be(0);
        (await _service.SharedMatchAsync(user, invitation, CancellationToken.None)).PlacesLeft.Should().Be(8);
    }

    [Fact]
    public async Task A_maybe_can_be_confirmed()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();
        await RespondAsync(user, invitation, RsvpAnswer.Maybe);

        // Act
        var rsvp = await RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Assert
        rsvp.MyResponse.Should().Be(RsvpResponse.Yes);
        rsvp.Maybe.Should().Be(0);
    }

    [Theory]
    [InlineData(RsvpAnswer.Yes)]
    [InlineData(RsvpAnswer.Maybe)]
    public async Task A_confirmed_or_hesitant_guest_can_withdraw_and_the_place_is_freed(RsvpAnswer first)
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();
        await RespondAsync(user, invitation, first);

        // Act
        var rsvp = await RespondAsync(user, invitation, RsvpAnswer.Withdraw);

        // Assert
        rsvp.MyResponse.Should().Be(RsvpResponse.Withdrawn);
        rsvp.Yes.Should().Be(0);
        (await _service.SharedMatchAsync(user, invitation, CancellationToken.None)).PlacesLeft.Should().Be(9);
    }

    [Theory]
    [InlineData(RsvpAnswer.No)]
    [InlineData(RsvpAnswer.Yes)]
    public async Task A_refusal_or_a_withdrawal_is_final(RsvpAnswer secondTry)
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();
        await RespondAsync(user, invitation, RsvpAnswer.No);

        // Act
        var change = () => RespondAsync(user, invitation, secondTry);

        // Assert
        (await CodeOfAsync(change)).Should().Be("locked");
        (await _service.SharedMatchAsync(user, invitation, CancellationToken.None)).Rsvp!.MyResponse
            .Should().Be(RsvpResponse.No);
    }

    [Fact]
    public async Task Another_invitation_from_the_organizer_lets_a_refused_guest_answer_again()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, firstInvitation, firstToken) = await JoinAsync();
        await RespondAsync(user, firstInvitation, RsvpAnswer.No);
        var second = await _service.CreateAsync(
            _organizer,
            new CreateInvitationRequest(InvitationTarget.Match, _matchId, "Match", Kickoff, null, 5, 7),
            LinkBase,
            CancellationToken.None);

        // Act
        _clock.Set(Start.AddHours(1));
        var sameLinkAgain = await _service.AcceptAsync(
            user, new AcceptInvitationRequest(firstToken, "Sami"), CancellationToken.None);
        var stillFinal = await CodeOfAsync(() => RespondAsync(user, firstInvitation, RsvpAnswer.Yes));
        var secondToken = second.Link[(second.Link.LastIndexOf('/') + 1)..];
        var newLink = await _service.AcceptAsync(
            user, new AcceptInvitationRequest(secondToken, "Sami"), CancellationToken.None);
        var rsvp = await RespondAsync(user, newLink.Joined.InvitationId, RsvpAnswer.Yes);

        // Assert
        sameLinkAgain.AlreadyMember.Should().BeTrue();
        stillFinal.Should().Be("locked");
        rsvp.MyResponse.Should().Be(RsvpResponse.Yes);
        (await _service.JoinedAsync(user, CancellationToken.None)).Items.Should().ContainSingle()
            .Which.InvitationId.Should().Be(newLink.Joined.InvitationId);
    }

    [Fact]
    public async Task A_guest_cannot_withdraw_before_answering_and_a_maybe_cannot_become_a_refusal()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();

        // Act
        var early = await CodeOfAsync(() => RespondAsync(user, invitation, RsvpAnswer.Withdraw));
        await RespondAsync(user, invitation, RsvpAnswer.Maybe);
        var refuse = await CodeOfAsync(() => RespondAsync(user, invitation, RsvpAnswer.No));

        // Assert
        early.Should().Be("locked");
        refuse.Should().Be("locked");
    }

    [Fact]
    public async Task A_late_maybe_is_removed_when_the_organizer_asked_for_it_and_without_a_scheduler()
    {
        // Arrange
        await PublishAsync(Match(MaybeAction.Remove, hours: 24));
        var (maybe, maybeInvitation, _) = await JoinAsync("Maybe");
        var (sure, sureInvitation, _) = await JoinAsync("Sure");
        await RespondAsync(maybe, maybeInvitation, RsvpAnswer.Maybe);
        await RespondAsync(sure, sureInvitation, RsvpAnswer.Yes);

        // Act
        _clock.Set(Kickoff.AddHours(-23));
        var view = await _service.SharedMatchAsync(maybe, maybeInvitation, CancellationToken.None);
        var confirm = () => RespondAsync(maybe, maybeInvitation, RsvpAnswer.Yes);

        // Assert
        view.Rsvp!.MyResponse.Should().Be(RsvpResponse.Removed);
        view.Rsvp.Yes.Should().Be(1);
        view.Rsvp.Maybe.Should().Be(0);
        (await CodeOfAsync(confirm)).Should().Be("locked");
    }

    [Fact]
    public async Task A_maybe_before_the_deadline_stays_and_can_still_be_confirmed()
    {
        // Arrange
        await PublishAsync(Match(MaybeAction.Remove, hours: 24));
        var (user, invitation, _) = await JoinAsync();
        await RespondAsync(user, invitation, RsvpAnswer.Maybe);
        _clock.Set(Kickoff.AddHours(-25));

        // Act
        var view = await _service.SharedMatchAsync(user, invitation, CancellationToken.None);
        var rsvp = await RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Assert
        view.Rsvp!.MyResponse.Should().Be(RsvpResponse.Maybe);
        view.Rsvp.MaybeDeadline.Should().Be(Kickoff.AddHours(-24));
        rsvp.MyResponse.Should().Be(RsvpResponse.Yes);
    }

    [Theory]
    [InlineData(MaybeAction.Remind)]
    [InlineData(MaybeAction.None)]
    public async Task A_late_maybe_stays_when_the_organizer_only_reminds_or_does_nothing(MaybeAction action)
    {
        // Arrange
        await PublishAsync(Match(action, hours: 24));
        var (user, invitation, _) = await JoinAsync();
        await RespondAsync(user, invitation, RsvpAnswer.Maybe);
        _clock.Set(Kickoff.AddHours(-2));

        // Act
        var view = await _service.SharedMatchAsync(user, invitation, CancellationToken.None);

        // Assert
        view.Rsvp!.MyResponse.Should().Be(RsvpResponse.Maybe);
        view.Rsvp.MaybeDeadline.Should().Be(action == MaybeAction.None ? null : Kickoff.AddHours(-24));
    }

    [Fact]
    public async Task A_new_maybe_is_refused_once_the_removal_deadline_has_passed()
    {
        // Arrange
        await PublishAsync(Match(MaybeAction.Remove, hours: 24));
        var (user, invitation, _) = await JoinAsync();
        _clock.Set(Kickoff.AddHours(-3));

        // Act
        var maybe = () => RespondAsync(user, invitation, RsvpAnswer.Maybe);
        var yes = await RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Assert
        (await CodeOfAsync(maybe)).Should().Be("closed");
        yes.MyResponse.Should().Be(RsvpResponse.Yes);
    }

    [Theory]
    [InlineData(MatchStatus.Cancelled)]
    [InlineData(MatchStatus.Finished)]
    public async Task A_match_that_is_cancelled_or_finished_takes_no_answers(MatchStatus status)
    {
        // Arrange
        await PublishAsync(Match(status: status));
        var (user, invitation, _) = await JoinAsync();

        // Act
        var answer = () => RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Assert
        (await CodeOfAsync(answer)).Should().Be("closed");
    }

    [Fact]
    public async Task A_match_that_has_started_takes_no_answers()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();
        _clock.Set(Kickoff.AddMinutes(1));

        // Act
        var answer = () => RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Assert
        (await CodeOfAsync(answer)).Should().Be("closed");
    }

    [Fact]
    public async Task Answers_are_hidden_from_other_guests_unless_the_organizer_decided_otherwise()
    {
        // Arrange
        await PublishAsync(Match(show: false));
        var (sami, samiInvitation, _) = await JoinAsync("Sami");
        var (karim, karimInvitation, _) = await JoinAsync("Karim");
        await RespondAsync(sami, samiInvitation, RsvpAnswer.Yes);

        // Act
        var hidden = await _service.SharedMatchAsync(karim, karimInvitation, CancellationToken.None);
        await PublishAsync(Match(show: true));
        var shown = await _service.SharedMatchAsync(karim, karimInvitation, CancellationToken.None);

        // Assert
        hidden.Rsvp!.Answers.Should().BeNull();
        hidden.Rsvp.Yes.Should().Be(1);
        shown.Rsvp!.Answers.Should().ContainSingle().Which.Should().Be(new RsvpEntry("Sami", RsvpResponse.Yes));
    }

    [Fact]
    public async Task The_organizer_sees_who_answered_what()
    {
        // Arrange
        await PublishAsync(Match());
        var (sami, samiInvitation, _) = await JoinAsync("Sami");
        await JoinAsync("Karim");
        await RespondAsync(sami, samiInvitation, RsvpAnswer.Maybe);

        // Act
        var list = await _service.ListAsync(_organizer, InvitationTarget.Match, _matchId, CancellationToken.None);

        // Assert
        list.Members.Single(m => m.DisplayName == "Sami").Response.Should().Be(RsvpResponse.Maybe);
        list.Members.Single(m => m.DisplayName == "Karim").Response.Should().BeNull();
    }

    [Fact]
    public async Task Listing_for_the_organizer_also_removes_late_maybes()
    {
        // Arrange
        await PublishAsync(Match(MaybeAction.Remove, hours: 24));
        var (user, invitation, _) = await JoinAsync("Sami");
        await RespondAsync(user, invitation, RsvpAnswer.Maybe);
        _clock.Set(Kickoff.AddHours(-1));

        // Act
        var list = await _service.ListAsync(_organizer, InvitationTarget.Match, _matchId, CancellationToken.None);

        // Assert
        list.Members.Single().Response.Should().Be(RsvpResponse.Removed);
    }

    [Fact]
    public async Task Nothing_can_be_answered_before_the_organizer_publishes_or_by_a_stranger()
    {
        // Arrange
        var (user, invitation, _) = await JoinAsync();

        // Act
        var unpublished = await CodeOfAsync(() => RespondAsync(user, invitation, RsvpAnswer.Yes));
        await PublishAsync(Match());
        var stranger = await CodeOfAsync(() => RespondAsync(Guid.NewGuid(), invitation, RsvpAnswer.Yes));

        // Assert
        unpublished.Should().Be("not_published");
        stranger.Should().Be("not_found");
    }

    [Fact]
    public async Task An_unknown_answer_is_refused()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();

        // Act
        var answer = () => RespondAsync(user, invitation, (RsvpAnswer)42);

        // Assert
        (await CodeOfAsync(answer)).Should().Be("invalid");
    }

    [Fact]
    public async Task Two_simultaneous_answers_cannot_both_win()
    {
        // Arrange
        await PublishAsync(Match());
        var (user, invitation, _) = await JoinAsync();
        await RespondAsync(user, invitation, RsvpAnswer.Yes);

        // Act
        var results = await Task.WhenAll(
            Try(() => RespondAsync(user, invitation, RsvpAnswer.Withdraw)),
            Try(() => RespondAsync(user, invitation, RsvpAnswer.Withdraw)));

        // Assert
        results.Any(ok => ok).Should().BeTrue();
        (await _service.SharedMatchAsync(user, invitation, CancellationToken.None)).Rsvp!.MyResponse
            .Should().Be(RsvpResponse.Withdrawn);

        static async Task<bool> Try(Func<Task<MatchRsvp>> action)
        {
            try
            {
                await action();
                return true;
            }
            catch (InvitationRequestException)
            {
                return false;
            }
        }
    }

    private sealed class MovingClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Set(DateTimeOffset value) => _now = value;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
