using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-071 : purge des vieux liens, rôle donné par le lien, date montrée à l'heure de l'organisateur.</summary>
public class InvitationFinishingTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryInvitationStore _store = new();
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();

    private InvitationService ServiceAt(DateTimeOffset now) => new(_store, new FixedAt(now));

    private static CreateInvitationRequest TeamLink(int days = 7, TeamRole role = TeamRole.Player, int uses = 10) =>
        new(InvitationTarget.Team, Guid.Empty, "Les Aigles", null, null, uses, days, role);

    private Task<CreatedInvitation> CreateAsync(
        InvitationService service, int days = 7, TeamRole role = TeamRole.Player, int uses = 10) =>
        service.CreateAsync(
            _owner, TeamLink(days, role, uses) with { TargetId = _teamId }, LinkBase, CancellationToken.None);

    private static string TokenOf(CreatedInvitation created) => created.Link[(created.Link.LastIndexOf('/') + 1)..];

    private Task<InvitationList> ListAsync(InvitationService service) =>
        service.ListAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

    [Fact]
    public async Task A_link_that_expired_long_ago_and_was_never_used_disappears_from_the_list()
    {
        // Arrange
        await CreateAsync(ServiceAt(Start), days: 1);
        var later = ServiceAt(Start.AddDays(1 + InvitationRules.PurgeAfterDays + 1));

        // Act
        var list = await ListAsync(later);

        // Assert
        list.Invitations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_link_that_expired_yesterday_is_still_listed()
    {
        // Arrange
        var created = await CreateAsync(ServiceAt(Start), days: 1);

        // Act
        var list = await ListAsync(ServiceAt(Start.AddDays(2)));

        // Assert
        list.Invitations.Single().Id.Should().Be(created.Invitation.Id);
        list.Invitations.Single().Status.Should().Be(InvitationStatus.Expired);
    }

    [Fact]
    public async Task A_revoked_link_is_purged_a_week_after_its_revocation()
    {
        // Arrange
        var service = ServiceAt(Start);
        var created = await CreateAsync(service);
        await service.RevokeAsync(_owner, created.Invitation.Id, CancellationToken.None);

        // Act
        var soon = await ListAsync(ServiceAt(Start.AddDays(1)));
        var later = await ListAsync(ServiceAt(Start.AddDays(InvitationRules.PurgeAfterDays + 1)));

        // Assert
        soon.Invitations.Should().ContainSingle();
        later.Invitations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_used_link_is_kept_because_the_memberships_hang_on_it()
    {
        // Arrange
        var service = ServiceAt(Start);
        var created = await CreateAsync(service, days: 1);
        await service.AcceptAsync(
            Guid.NewGuid(), new AcceptInvitationRequest(TokenOf(created), "Sami"), CancellationToken.None);

        // Act
        var list = await ListAsync(ServiceAt(Start.AddDays(60)));

        // Assert
        list.Invitations.Should().ContainSingle();
        list.Members.Should().ContainSingle();
    }

    [Fact]
    public async Task The_purge_never_touches_the_links_of_another_team()
    {
        // Arrange
        var created = await CreateAsync(ServiceAt(Start), days: 1);
        var otherTeam = Guid.NewGuid();

        // Act
        await ServiceAt(Start.AddDays(60)).ListAsync(_owner, InvitationTarget.Team, otherTeam, CancellationToken.None);
        var list = await ListAsync(ServiceAt(Start.AddDays(2)));

        // Assert
        list.Invitations.Single().Id.Should().Be(created.Invitation.Id);
    }

    [Theory]
    [InlineData(TeamRole.Organizer)]
    [InlineData(TeamRole.Coach)]
    public async Task The_role_of_the_link_is_given_to_the_person_who_joins(TeamRole role)
    {
        // Arrange
        var service = ServiceAt(Start);
        var created = await CreateAsync(service, role: role);
        var guest = Guid.NewGuid();

        // Act
        var accepted = await service.AcceptAsync(
            guest, new AcceptInvitationRequest(TokenOf(created), "Sami"), CancellationToken.None);
        var joined = await service.JoinedAsync(guest, CancellationToken.None);
        var list = await ListAsync(service);

        // Assert
        accepted.Joined.Role.Should().Be(role);
        joined.Items.Single().Role.Should().Be(role);
        list.Members.Single().Role.Should().Be(role);
        list.Invitations.Single().Role.Should().Be(role);
    }

    [Fact]
    public async Task A_player_link_never_lowers_a_role_already_held()
    {
        // Arrange
        var service = ServiceAt(Start);
        var coachLink = await CreateAsync(service, role: TeamRole.Coach);
        var playerLink = await CreateAsync(service);
        var guest = Guid.NewGuid();
        await service.AcceptAsync(guest, new AcceptInvitationRequest(TokenOf(coachLink), "Sami"), CancellationToken.None);

        // Act
        var accepted = await service.AcceptAsync(
            guest, new AcceptInvitationRequest(TokenOf(playerLink), "Sami"), CancellationToken.None);

        // Assert
        accepted.Joined.Role.Should().Be(TeamRole.Coach);
    }

    [Fact]
    public async Task A_higher_link_raises_the_role_of_a_member_who_was_a_player()
    {
        // Arrange
        var service = ServiceAt(Start);
        var playerLink = await CreateAsync(service);
        var organizerLink = await CreateAsync(service, role: TeamRole.Organizer);
        var guest = Guid.NewGuid();
        await service.AcceptAsync(guest, new AcceptInvitationRequest(TokenOf(playerLink), "Sami"), CancellationToken.None);

        // Act
        var accepted = await service.AcceptAsync(
            guest, new AcceptInvitationRequest(TokenOf(organizerLink), "Sami"), CancellationToken.None);

        // Assert
        accepted.Joined.Role.Should().Be(TeamRole.Organizer);
    }

    [Fact]
    public async Task A_link_cannot_give_the_president_role_nor_a_role_outside_a_team()
    {
        // Arrange
        var service = ServiceAt(Start);
        var president = TeamLink(role: TeamRole.President) with { TargetId = _teamId };
        var match = new CreateInvitationRequest(
            InvitationTarget.Match, Guid.NewGuid(), "Match", Start.AddDays(3), null, 10, 7, TeamRole.Coach);

        // Act
        var presidentCode = await CodeOfAsync(() => service.CreateAsync(_owner, president, LinkBase, CancellationToken.None));
        var matchCode = await CodeOfAsync(() => service.CreateAsync(_owner, match, LinkBase, CancellationToken.None));

        // Assert
        presidentCode.Should().Be("invalid");
        matchCode.Should().Be("invalid");
    }

    [Fact]
    public async Task The_preview_shows_the_start_at_the_organizers_offset()
    {
        // Arrange
        var service = ServiceAt(Start);
        var startsAt = new DateTimeOffset(2026, 12, 24, 20, 0, 0, TimeSpan.FromHours(1));
        var created = await service.CreateAsync(
            _owner,
            new CreateInvitationRequest(InvitationTarget.Match, Guid.NewGuid(), "Match", startsAt, null, 10, 7),
            LinkBase,
            CancellationToken.None);

        // Act
        var preview = await service.PreviewAsync(TokenOf(created), CancellationToken.None);

        // Assert
        preview!.StartsAt!.Value.Offset.Should().Be(TimeSpan.FromHours(1));
        preview.StartsAt.Value.Hour.Should().Be(20);
        created.Invitation.StartsAt!.Value.Offset.Should().Be(TimeSpan.FromHours(1));
    }

    [Theory]
    [InlineData(0, "2026-12-24 20:00 UTC")]
    [InlineData(60, "2026-12-24 20:00 UTC+01:00")]
    [InlineData(-300, "2026-12-24 20:00 UTC-05:00")]
    [InlineData(330, "2026-12-24 20:00 UTC+05:30")]
    public void The_page_writes_the_local_time_and_its_offset(int offsetMinutes, string expected)
    {
        // Arrange
        var start = new DateTimeOffset(2026, 12, 24, 20, 0, 0, TimeSpan.FromMinutes(offsetMinutes));

        // Act
        var text = InvitationPage.FormatStart(start);

        // Assert
        text.Should().Be(expected);
    }

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    private sealed class FixedAt : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedAt(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
