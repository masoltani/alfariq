using AlFariq.Application;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-024 : réunir les profils créés sur deux appareils.</summary>
public sealed class ProfileMergerTests
{
    private readonly Fixture _fixture = new();
    private readonly FakeClock _clock = new();
    private readonly ServiceProvider _app;

    public ProfileMergerTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDocumentStore>(new InMemoryDocumentStore());
        services.AddSingleton<TimeProvider>(_clock);
        services.AddAlFariqApplication();
        services.AddLocalRepository<Profile>(LocalSchema.ProfilesStore);
        services.AddLocalRepository<Player>(LocalSchema.PlayersStore);
        services.AddLocalRepository<MatchParticipant>(LocalSchema.MatchParticipantsStore);
        services.AddLocalRepository<MatchEvent>(LocalSchema.MatchEventsStore);
        services.AddLocalRepository<TeamMember>(LocalSchema.TeamMembersStore);
        _app = services.BuildServiceProvider();
    }

    private IRepository<T> Repository<T>() where T : Entity => _app.GetRequiredService<IRepository<T>>();

    private Task<bool> MergeAsync() => _app.GetRequiredService<IProfileMerger>().MergeAsync();

    // Un profil et sa fiche « moi », comme les crée un appareil ; l'horloge avance entre deux appareils.
    private async Task<(Profile Profile, Player Me)> DeviceAsync(
        string nickname, ProfileVisibility visibility, string? bio = null)
    {
        _clock.Advance(TimeSpan.FromHours(1));
        var profile = await Repository<Profile>().AddAsync(
            new Profile { Nickname = nickname, Visibility = visibility, Bio = bio });
        var me = await Repository<Player>().AddAsync(new Player { Name = nickname, ProfileId = profile.Id });
        return (profile, me);
    }

    [Fact]
    public async Task The_oldest_profile_is_kept_and_completed_by_the_most_recent_values()
    {
        // Arrange
        var bio = _fixture.Create<string>();
        var (first, me) = await DeviceAsync("Sami", ProfileVisibility.Private, bio);
        var nickname = _fixture.Create<string>();
        await DeviceAsync(nickname, ProfileVisibility.Public);

        // Act
        var changed = await MergeAsync();

        // Assert
        changed.Should().BeTrue();
        var profile = (await Repository<Profile>().ListAsync()).Should().ContainSingle().Subject;
        profile.Id.Should().Be(first.Id);
        profile.Nickname.Should().Be(nickname);
        profile.Bio.Should().Be(bio);
        profile.Visibility.Should().Be(ProfileVisibility.Private);
        (await Repository<Player>().ListAsync()).Should().ContainSingle().Which.Id.Should().Be(me.Id);
    }

    [Fact]
    public async Task Matches_and_events_of_the_duplicate_player_move_to_the_kept_one()
    {
        // Arrange
        var (_, me) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var (_, duplicate) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var matchId = _fixture.Create<Guid>();
        await Repository<MatchParticipant>().AddAsync(
            new MatchParticipant { MatchId = matchId, PlayerId = duplicate.Id });
        await Repository<MatchEvent>().AddAsync(
            new MatchEvent { MatchId = matchId, PlayerId = duplicate.Id, Type = MatchEventType.Goal });

        // Act
        await MergeAsync();

        // Assert
        (await Repository<MatchParticipant>().ListAsync()).Should().ContainSingle()
            .Which.PlayerId.Should().Be(me.Id);
        (await Repository<MatchEvent>().ListAsync()).Should().ContainSingle().Which.PlayerId.Should().Be(me.Id);
    }

    [Fact]
    public async Task Both_players_in_the_same_match_leave_a_single_entry_with_its_team()
    {
        // Arrange
        var (_, me) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var (_, duplicate) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var matchId = _fixture.Create<Guid>();
        await Repository<MatchParticipant>().AddAsync(new MatchParticipant { MatchId = matchId, PlayerId = me.Id });
        await Repository<MatchParticipant>().AddAsync(
            new MatchParticipant { MatchId = matchId, PlayerId = duplicate.Id, Side = TeamSide.B });

        // Act
        await MergeAsync();

        // Assert
        var entry = (await Repository<MatchParticipant>().ListAsync()).Should().ContainSingle().Subject;
        entry.PlayerId.Should().Be(me.Id);
        entry.Side.Should().Be(TeamSide.B);
    }

    [Fact]
    public async Task The_squad_membership_of_the_duplicate_player_moves_to_the_kept_one()
    {
        // Arrange
        var (_, me) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var (_, duplicate) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var teamId = _fixture.Create<Guid>();
        var otherTeamId = _fixture.Create<Guid>();
        await Repository<TeamMember>().AddAsync(new TeamMember { TeamId = teamId, PlayerId = me.Id });
        await Repository<TeamMember>().AddAsync(new TeamMember { TeamId = teamId, PlayerId = duplicate.Id });
        await Repository<TeamMember>().AddAsync(new TeamMember { TeamId = otherTeamId, PlayerId = duplicate.Id });

        // Act
        await MergeAsync();

        // Assert
        var members = await Repository<TeamMember>().ListAsync();
        members.Should().HaveCount(2);
        members.Select(member => member.PlayerId).Distinct().Should().ContainSingle().Which.Should().Be(me.Id);
        members.Select(member => member.TeamId).Should().BeEquivalentTo([teamId, otherTeamId]);
    }

    [Fact]
    public async Task The_person_keeps_the_highest_role_when_both_player_sheets_were_in_the_team()
    {
        // Arrange
        var (_, me) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var (_, duplicate) = await DeviceAsync("Sami", ProfileVisibility.Private);
        var teamId = _fixture.Create<Guid>();
        await Repository<TeamMember>().AddAsync(new TeamMember { TeamId = teamId, PlayerId = me.Id, Role = TeamRole.Player });
        await Repository<TeamMember>().AddAsync(
            new TeamMember { TeamId = teamId, PlayerId = duplicate.Id, Role = TeamRole.President });

        // Act
        await MergeAsync();

        // Assert
        var members = await Repository<TeamMember>().ListAsync();
        var kept = members.Should().ContainSingle().Subject;
        kept.PlayerId.Should().Be(me.Id);
        kept.Role.Should().Be(TeamRole.President);
    }

    [Fact]
    public async Task With_a_single_profile_nothing_changes()
    {
        // Arrange
        await DeviceAsync("Sami", ProfileVisibility.Teams);
        await MergeAsync();

        // Act
        var changed = await MergeAsync();

        // Assert
        changed.Should().BeFalse();
    }
}
