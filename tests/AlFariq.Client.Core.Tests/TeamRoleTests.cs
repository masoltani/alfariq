using AlFariq.Application;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-025 : rôles dans l'équipe, droits et transmission de la présidence.</summary>
public sealed class TeamRoleTests : IDisposable
{
    private readonly Fixture _fixture = new();
    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    private TeamService Teams => _app.GetRequiredService<TeamService>();

    private IRepository<TeamMember> Rows => _app.GetRequiredService<IRepository<TeamMember>>();

    public void Dispose() => _app.Dispose();

    private TeamInput NewTeam() => new(_fixture.Create<string>()[..8], SportCatalog.FootballCode, "green", 5);

    private async Task<Player> MeAsync()
    {
        await _app.GetRequiredService<ProfileService>().SaveAsync(new ProfileInput(_fixture.Create<string>()[..6]));
        return (await _app.GetRequiredService<PlayerService>().ListAsync()).Single(p => p.ProfileId is not null);
    }

    private async Task<Player> AddPlayerAsync(Guid teamId) =>
        await Teams.AddNewPlayerAsync(teamId, new PlayerInput(_fixture.Create<string>()[..6]));

    // Je ne suis plus président : un autre joueur l'est, et mon rôle est celui donné.
    private async Task<(Team Team, Player Me, Player President)> AsMemberAsync(TeamRole myRole)
    {
        var me = await MeAsync();
        var team = await Teams.CreateAsync(NewTeam());
        var president = await AddPlayerAsync(team.Id);
        await Teams.TransferPresidencyAsync(team.Id, president.Id);
        var mine = (await Rows.ListAsync()).Single(row => row.TeamId == team.Id && row.PlayerId == me.Id);
        mine.Role = myRole;
        await Rows.UpdateAsync(mine);
        return (team, me, president);
    }

    [Fact]
    public async Task The_creator_is_the_president_and_a_member_of_the_team()
    {
        // Arrange
        var me = await MeAsync();

        // Act
        var team = await Teams.CreateAsync(NewTeam());

        // Assert
        var detail = (await Teams.GetDetailAsync(team.Id))!;
        detail.Roles.Should().ContainSingle().Which.Should().Be(new KeyValuePair<Guid, TeamRole>(me.Id, TeamRole.President));
        detail.Members.Should().ContainSingle().Which.Id.Should().Be(me.Id);
        detail.Access.CanEditSquad.Should().BeTrue();
        detail.Access.CanManageTeam.Should().BeTrue();
    }

    [Fact]
    public async Task A_team_without_a_president_stays_open_to_the_device_owner()
    {
        // Arrange
        var team = await Teams.CreateAsync(NewTeam());
        var player = await _app.GetRequiredService<PlayerService>().AddAsync(new PlayerInput(_fixture.Create<string>()[..6]));

        // Act
        await Teams.SetMembersAsync(team.Id, [player.Id]);
        await Teams.ArchiveAsync(team.Id);

        // Assert
        var detail = (await Teams.GetDetailAsync(team.Id))!;
        detail.Access.HasPresident.Should().BeFalse();
        detail.Team.IsArchived.Should().BeTrue();
        detail.Members.Should().ContainSingle();
    }

    [Fact]
    public async Task The_coach_edits_the_squad_but_not_the_team_or_the_roles()
    {
        // Arrange
        var (team, _, president) = await AsMemberAsync(TeamRole.Coach);
        var newcomer = await _app.GetRequiredService<PlayerService>().AddAsync(new PlayerInput("Newcomer"));
        var players = (await Teams.GetDetailAsync(team.Id))!.Members.Select(p => p.Id).Append(newcomer.Id).ToList();

        // Act
        await Teams.SetMembersAsync(team.Id, players);
        var archive = () => Teams.ArchiveAsync(team.Id);
        var setRole = () => Teams.SetRoleAsync(team.Id, newcomer.Id, TeamRole.Organizer);
        var handOver = () => Teams.TransferPresidencyAsync(team.Id, newcomer.Id);

        // Assert
        (await Teams.GetDetailAsync(team.Id))!.Members.Should().Contain(p => p.Id == newcomer.Id);
        await archive.Should().ThrowAsync<TeamAccessDeniedException>();
        await setRole.Should().ThrowAsync<TeamAccessDeniedException>();
        await handOver.Should().ThrowAsync<TeamAccessDeniedException>();
        (await Teams.GetDetailAsync(team.Id))!.Roles[president.Id].Should().Be(TeamRole.President);
    }

    [Theory]
    [InlineData(TeamRole.Player)]
    [InlineData(TeamRole.Organizer)]
    public async Task A_player_or_an_organizer_cannot_change_the_squad(TeamRole role)
    {
        // Arrange
        var (team, me, _) = await AsMemberAsync(role);

        // Act
        var setMembers = () => Teams.SetMembersAsync(team.Id, [me.Id]);
        var addPlayer = () => Teams.AddNewPlayerAsync(team.Id, new PlayerInput("Sami"));
        var update = () => Teams.UpdateAsync(team.Id, NewTeam());
        var delete = () => Teams.DeleteAsync(team.Id);

        // Assert
        await setMembers.Should().ThrowAsync<TeamAccessDeniedException>();
        await addPlayer.Should().ThrowAsync<TeamAccessDeniedException>();
        await update.Should().ThrowAsync<TeamAccessDeniedException>();
        await delete.Should().ThrowAsync<TeamAccessDeniedException>();
        (await Teams.GetDetailAsync(team.Id))!.Access.CanEditSquad.Should().BeFalse();
    }

    [Fact]
    public async Task The_president_cannot_leave_the_team_without_handing_over()
    {
        // Arrange
        var me = await MeAsync();
        var team = await Teams.CreateAsync(NewTeam());
        var other = await AddPlayerAsync(team.Id);

        // Act
        var leave = () => Teams.SetMembersAsync(team.Id, [other.Id]);

        // Assert
        await leave.Should().ThrowAsync<PresidentMustHandOverException>();
        (await Teams.GetDetailAsync(team.Id))!.Roles.Should().ContainKey(me.Id).WhoseValue.Should().Be(TeamRole.President);
    }

    [Fact]
    public async Task Handing_over_leaves_a_single_president_and_the_former_one_becomes_a_player()
    {
        // Arrange
        var me = await MeAsync();
        var team = await Teams.CreateAsync(NewTeam());
        var next = await AddPlayerAsync(team.Id);

        // Act
        await Teams.TransferPresidencyAsync(team.Id, next.Id);

        // Assert
        var detail = (await Teams.GetDetailAsync(team.Id))!;
        detail.Roles[next.Id].Should().Be(TeamRole.President);
        detail.Roles[me.Id].Should().Be(TeamRole.Player);
        detail.Roles.Values.Count(role => role == TeamRole.President).Should().Be(1);
        detail.Access.CanManageTeam.Should().BeFalse();
    }

    [Fact]
    public async Task The_president_role_cannot_be_given_or_taken_away_by_a_role_change()
    {
        // Arrange
        var me = await MeAsync();
        var team = await Teams.CreateAsync(NewTeam());
        var other = await AddPlayerAsync(team.Id);

        // Act
        var promote = () => Teams.SetRoleAsync(team.Id, other.Id, TeamRole.President);
        var demote = () => Teams.SetRoleAsync(team.Id, me.Id, TeamRole.Player);
        var stranger = () => Teams.SetRoleAsync(team.Id, _fixture.Create<Guid>(), TeamRole.Coach);

        // Assert
        await promote.Should().ThrowAsync<ArgumentException>();
        await demote.Should().ThrowAsync<PresidentMustHandOverException>();
        await stranger.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Roles_are_kept_when_the_squad_changes()
    {
        // Arrange
        await MeAsync();
        var team = await Teams.CreateAsync(NewTeam());
        var coach = await AddPlayerAsync(team.Id);
        var leaver = await AddPlayerAsync(team.Id);
        await Teams.SetRoleAsync(team.Id, coach.Id, TeamRole.Coach);
        var squad = (await Teams.GetDetailAsync(team.Id))!.Members.Select(p => p.Id).Where(id => id != leaver.Id);

        // Act
        await Teams.SetMembersAsync(team.Id, squad);

        // Assert
        var detail = (await Teams.GetDetailAsync(team.Id))!;
        detail.Roles[coach.Id].Should().Be(TeamRole.Coach);
        detail.Roles.Should().NotContainKey(leaver.Id);
    }

    [Fact]
    public async Task The_same_person_can_have_different_roles_in_different_teams()
    {
        // Arrange
        var me = await MeAsync();
        var mine = await Teams.CreateAsync(NewTeam());
        var (other, _, _) = await AsMemberAsync(TeamRole.Organizer);

        // Act
        var roles = new[] { mine.Id, other.Id }
            .Select(id => Teams.GetDetailAsync(id).GetAwaiter().GetResult()!.Access.MyRole)
            .ToList();

        // Assert
        roles.Should().Equal(TeamRole.President, TeamRole.Organizer);
        me.ProfileId.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false, null, true)]
    [InlineData(true, TeamRole.President, true)]
    [InlineData(true, TeamRole.Coach, true)]
    [InlineData(true, TeamRole.Organizer, true)]
    [InlineData(true, TeamRole.Player, false)]
    [InlineData(true, null, false)]
    public void Who_can_invite_depends_on_the_role_in_the_team(bool hasPresident, TeamRole? role, bool expected)
    {
        // Arrange
        var access = new TeamAccess(hasPresident, role);

        // Act
        var canInvite = access.CanInvite;

        // Assert
        canInvite.Should().Be(expected);
    }
}
