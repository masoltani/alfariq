using System.Text.Json.Nodes;
using AlFariq.Application;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-034 : la sauvegarde (format 3) et la fusion contiennent les équipes.</summary>
public sealed class TeamBackupTests
{
    private static readonly DateTimeOffset Day = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();

    private Team NewTeam(DateTimeOffset? updatedAt = null, string? name = null) => new()
    {
        Name = name ?? _fixture.Create<string>()[..8],
        PlayersPerSide = 5,
        CreatedAt = Day,
        UpdatedAt = updatedAt ?? Day,
    };

    private DataSnapshot WithTeam(Team team) => DataSnapshot.Empty with
    {
        Teams = [team],
        Members = [new TeamMember { TeamId = team.Id, PlayerId = _fixture.Create<Guid>(), CreatedAt = Day, UpdatedAt = Day }],
    };

    [Fact]
    public void Teams_and_squads_survive_a_backup_and_restore()
    {
        // Arrange
        var data = WithTeam(NewTeam());

        // Act
        var read = BackupCodec.Read(BackupCodec.Write(data, Day, "0.31.0"));

        // Assert
        read.Error.Should().BeNull();
        read.Content!.Data.Teams.Should().ContainSingle().Which.Id.Should().Be(data.Teams[0].Id);
        read.Content.Data.Members.Should().ContainSingle().Which.PlayerId.Should().Be(data.Members[0].PlayerId);
        BackupCodec.FormatVersion.Should().Be(3);
    }

    [Fact]
    public void Roles_survive_a_backup_and_a_file_without_roles_reads_as_players()
    {
        // Arrange
        var team = NewTeam();
        var coach = new TeamMember { TeamId = team.Id, PlayerId = _fixture.Create<Guid>(), Role = TeamRole.Coach, CreatedAt = Day, UpdatedAt = Day };
        var data = DataSnapshot.Empty with { Teams = [team], Members = [coach] };
        var json = BackupCodec.Write(data, Day, "0.32.0");

        // Act
        var read = BackupCodec.Read(json);
        var legacy = BackupCodec.Read(json.Replace("\"role\":\"Coach\"", "\"x\":1").Replace("\"role\": \"Coach\"", "\"x\": 1"));

        // Assert
        read.Content!.Data.Members.Should().ContainSingle().Which.Role.Should().Be(TeamRole.Coach);
        legacy.Content!.Data.Members.Should().ContainSingle().Which.Role.Should().Be(TeamRole.Player);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_file_from_an_older_version_without_teams_is_still_importable(int version)
    {
        // Arrange
        var json = JsonNode.Parse(BackupCodec.Write(WithTeam(NewTeam()), Day, "0.30.0"))!;
        json["formatVersion"] = version;
        json["data"]!.AsObject().Remove("teams");
        json["data"]!.AsObject().Remove("members");

        // Act
        var read = BackupCodec.Read(json.ToJsonString());

        // Assert
        read.Error.Should().BeNull();
        read.Content!.Data.Teams.Should().BeEmpty();
        read.Content.Data.Members.Should().BeEmpty();
    }

    [Fact]
    public void A_version_3_file_without_its_teams_is_corrupted()
    {
        // Arrange
        var json = JsonNode.Parse(BackupCodec.Write(WithTeam(NewTeam()), Day, "0.31.0"))!;
        json["data"]!.AsObject().Remove("teams");

        // Act
        var read = BackupCodec.Read(json.ToJsonString());

        // Assert
        read.Error.Should().Be(BackupError.Corrupted);
        read.Section.Should().Be(BackupSection.Teams);
    }

    [Fact]
    public void A_merge_keeps_the_most_recent_version_of_a_team_and_adds_the_new_ones()
    {
        // Arrange
        var device = NewTeam(Day, "Ancien nom");
        var renamed = new Team
        {
            Name = "Nouveau nom", PlayersPerSide = 5, CreatedAt = Day, UpdatedAt = Day.AddHours(1),
        };
        typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(renamed, device.Id);
        var added = NewTeam();

        // Act
        var merged = DataMerge.Merge(
            DataSnapshot.Empty with { Teams = [device] },
            DataSnapshot.Empty with { Teams = [renamed, added] });

        // Assert
        merged.Data.Teams.Should().HaveCount(2);
        merged.Data.Teams.Single(team => team.Id == device.Id).Name.Should().Be("Nouveau nom");
    }
}
