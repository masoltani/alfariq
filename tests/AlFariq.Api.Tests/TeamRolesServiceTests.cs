using AlFariq.Domain;

namespace AlFariq.Api.Tests;

/// <summary>US-069 : les rôles sont gardés et appliqués par le serveur, jamais lus dans ce que le client envoie.</summary>
public class TeamRolesServiceTests
{
    private const string LinkBase = "https://api.example.test";

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryInvitationStore _store = new();
    private readonly InvitationService _service;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _teamId = Guid.NewGuid();

    public TeamRolesServiceTests() => _service = new InvitationService(_store, new FixedClock(Start));

    private static TeamSnapshot Team(params SharedMember[] members) => new(
        "Les Aigles", SportCatalog.FootballCode, "green", 5, members, []);

    private Task PublishAsync(TeamSnapshot team) =>
        _service.PublishTeamAsync(_owner, _teamId, team, CancellationToken.None);

    private async Task<(Guid User, Guid Invitation)> JoinAsync(string name)
    {
        var created = await _service.CreateAsync(
            _owner,
            new CreateInvitationRequest(InvitationTarget.Team, _teamId, "Les Aigles", null, null, 20, 7),
            LinkBase,
            CancellationToken.None);
        var token = created.Link[(created.Link.LastIndexOf('/') + 1)..];
        var user = Guid.NewGuid();
        var accepted = await _service.AcceptAsync(user, new AcceptInvitationRequest(token, name), CancellationToken.None);
        return (user, accepted.Joined.InvitationId);
    }

    private Task<TeamRole> SetRoleAsync(Guid member, TeamRole role) =>
        _service.SetMemberRoleAsync(_owner, _teamId, member, new SetRoleRequest(role), CancellationToken.None);

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    [Fact]
    public async Task A_new_member_is_a_player_until_the_owner_says_otherwise()
    {
        // Arrange
        await PublishAsync(Team());

        // Act
        var guest = await JoinAsync("Sami");
        var joined = await _service.JoinedAsync(guest.User, CancellationToken.None);
        var shared = await _service.SharedTeamAsync(guest.User, guest.Invitation, CancellationToken.None);

        // Assert
        joined.Items.Single().Role.Should().Be(TeamRole.Player);
        shared.MyRole.Should().Be(TeamRole.Player);
    }

    [Fact]
    public async Task The_role_given_by_the_owner_is_seen_by_the_member_and_by_the_owner()
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");

        // Act
        await SetRoleAsync(guest.User, TeamRole.Coach);
        var joined = await _service.JoinedAsync(guest.User, CancellationToken.None);
        var shared = await _service.SharedTeamAsync(guest.User, guest.Invitation, CancellationToken.None);
        var list = await _service.ListAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        joined.Items.Single().Role.Should().Be(TeamRole.Coach);
        shared.MyRole.Should().Be(TeamRole.Coach);
        list.Members.Single().Role.Should().Be(TeamRole.Coach);
    }

    [Fact]
    public async Task The_role_the_published_snapshot_announces_is_never_trusted()
    {
        // Arrange
        await PublishAsync(Team(new SharedMember("Sami", TeamRole.President, null)));
        var guest = await JoinAsync("Sami");

        // Act
        var shared = await _service.SharedTeamAsync(guest.User, guest.Invitation, CancellationToken.None);
        var create = () => _service.CreateMemberLinkAsync(
            guest.User, guest.Invitation, new CreateMemberLinkRequest(5, 7), LinkBase, CancellationToken.None);

        // Assert
        shared.MyRole.Should().Be(TeamRole.Player);
        (await CodeOfAsync(create)).Should().Be("forbidden");
    }

    [Fact]
    public async Task The_president_role_is_transferred_not_assigned()
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");

        // Act
        var assign = () => SetRoleAsync(guest.User, TeamRole.President);

        // Assert
        (await CodeOfAsync(assign)).Should().Be("invalid");
    }

    [Fact]
    public async Task A_role_can_only_be_given_to_someone_who_joined_the_team_of_the_caller()
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");
        var otherOwner = Guid.NewGuid();

        // Act
        var stranger = () => SetRoleAsync(Guid.NewGuid(), TeamRole.Coach);
        var notMine = () => _service.SetMemberRoleAsync(
            otherOwner, _teamId, guest.User, new SetRoleRequest(TeamRole.Coach), CancellationToken.None);

        // Assert
        (await CodeOfAsync(stranger)).Should().Be("not_found");
        (await CodeOfAsync(notMine)).Should().Be("not_found");
    }

    [Theory]
    [InlineData(TeamRole.Coach)]
    [InlineData(TeamRole.Organizer)]
    public async Task A_coach_or_an_organizer_can_create_a_link_in_the_name_of_the_owner(TeamRole role)
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");
        await SetRoleAsync(guest.User, role);

        // Act
        var created = await _service.CreateMemberLinkAsync(
            guest.User, guest.Invitation, new CreateMemberLinkRequest(5, 7), LinkBase, CancellationToken.None);
        var list = await _service.ListAsync(_owner, InvitationTarget.Team, _teamId, CancellationToken.None);

        // Assert
        created.Invitation.Target.Should().Be(InvitationTarget.Team);
        created.Invitation.TargetId.Should().Be(_teamId);
        list.Invitations.Should().Contain(link => link.Id == created.Invitation.Id);
    }

    [Fact]
    public async Task A_player_can_not_create_a_link()
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");

        // Act
        var create = () => _service.CreateMemberLinkAsync(
            guest.User, guest.Invitation, new CreateMemberLinkRequest(5, 7), LinkBase, CancellationToken.None);

        // Assert
        (await CodeOfAsync(create)).Should().Be("forbidden");
    }

    [Fact]
    public async Task Someone_who_never_joined_can_not_create_a_link()
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");

        // Act
        var create = () => _service.CreateMemberLinkAsync(
            Guid.NewGuid(), guest.Invitation, new CreateMemberLinkRequest(5, 7), LinkBase, CancellationToken.None);

        // Assert
        (await CodeOfAsync(create)).Should().Be("not_found");
    }

    [Fact]
    public async Task A_member_link_follows_the_same_limits_as_the_owner_links()
    {
        // Arrange
        await PublishAsync(Team());
        var guest = await JoinAsync("Sami");
        await SetRoleAsync(guest.User, TeamRole.Coach);

        // Act
        var invalid = () => _service.CreateMemberLinkAsync(
            guest.User, guest.Invitation, new CreateMemberLinkRequest(0, 7), LinkBase, CancellationToken.None);

        // Assert
        (await CodeOfAsync(invalid)).Should().Be("invalid");
    }

    [Fact]
    public async Task A_member_can_not_publish_in_the_place_of_the_owner()
    {
        // Arrange
        await PublishAsync(Team(new SharedMember("Karim", TeamRole.President, null)));
        var guest = await JoinAsync("Sami");
        await SetRoleAsync(guest.User, TeamRole.Coach);

        // Act
        await _service.PublishTeamAsync(
            guest.User, _teamId, Team(new SharedMember("Intrus", TeamRole.President, null)), CancellationToken.None);
        var shared = await _service.SharedTeamAsync(guest.User, guest.Invitation, CancellationToken.None);

        // Assert
        shared.Team.Members.Single().Name.Should().Be("Karim");
    }

    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
