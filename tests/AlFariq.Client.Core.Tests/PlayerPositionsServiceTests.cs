using AlFariq.Application;
using AlFariq.Domain;
using AlFariq.Domain.Players;

using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>Plusieurs postes favoris notés par joueur (US-048), à travers les services et la sauvegarde.</summary>
public sealed class PlayerPositionsServiceTests : IDisposable
{
    private const string Keeper = "football.goalkeeper";
    private const string Defender = "football.defender";
    private const string Striker = "football.striker";

    private readonly Fixture _fixture = new();
    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    public void Dispose() => _app.Dispose();

    private PlayerService Players => _app.GetRequiredService<PlayerService>();

    private ProfileService Profiles => _app.GetRequiredService<ProfileService>();

    private PlayerInput InputWith(params PlayerPosition[] positions) =>
        new(_fixture.Create<string>()[..8], positions.FirstOrDefault()?.Code) { Positions = positions };

    [Fact]
    public async Task Favourite_positions_are_saved_in_order_with_their_ratings()
    {
        // Arrange
        var input = InputWith(new(Defender, 4), new(Striker, 2), new(Keeper, 1));

        // Act
        var added = await Players.AddAsync(input);

        // Assert
        var stored = await Players.FindAsync(added.Id);
        stored!.PreferredPositionCode.Should().Be(Defender);
        stored.Positions.Select(position => (position.Code, position.Rating))
            .Should().Equal((Defender, 4), (Striker, 2), (Keeper, 1));
    }

    [Fact]
    public async Task A_single_position_without_list_is_rated_three()
    {
        // Arrange
        var input = new PlayerInput("Sami", Defender);

        // Act
        var added = await Players.AddAsync(input);

        // Assert
        added.GetRatedPositions().Should().ContainSingle()
            .Which.Rating.Should().Be(PlayerPosition.DefaultRating);
    }

    [Fact]
    public async Task Updating_with_the_same_single_position_keeps_its_rating()
    {
        // Arrange
        var added = await Players.AddAsync(InputWith(new(Defender, 5), new(Keeper, 2)));

        // Act
        var updated = await Players.UpdateAsync(added.Id, new PlayerInput("Sami", Defender));

        // Assert
        updated.Positions.Select(position => (position.Code, position.Rating))
            .Should().Equal((Defender, 5), (Keeper, 2));
    }

    [Fact]
    public async Task More_than_five_positions_are_refused()
    {
        // Arrange
        var positions = SportCatalog.Default.PositionCodes.Take(Player.MaxPositions + 1)
            .Select(code => new PlayerPosition(code)).ToArray();

        // Act
        var add = () => Players.AddAsync(InputWith(positions));

        // Assert
        await add.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task The_same_position_twice_is_refused()
    {
        // Arrange
        var input = InputWith(new(Defender, 4), new(Defender, 2));

        // Act
        var add = () => Players.AddAsync(input);

        // Assert
        await add.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task A_rating_outside_one_to_five_is_refused(int rating)
    {
        // Arrange
        var input = InputWith(new PlayerPosition(Defender, rating));

        // Act
        var add = () => Players.AddAsync(input);

        // Assert
        await add.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task An_unknown_position_is_refused()
    {
        // Arrange
        var input = InputWith(new PlayerPosition("football.unknown", 3));

        // Act
        var add = () => Players.AddAsync(input);

        // Assert
        await add.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task The_profile_position_becomes_the_main_one_of_the_own_player_and_keeps_the_other_ratings()
    {
        // Arrange
        await Profiles.SaveAsync(new ProfileInput("Sam", "football", Keeper));
        var me = (await Players.ListAsync()).Single(player => player.ProfileId is not null);
        await Players.UpdateAsync(me.Id, InputWith(new(Keeper, 4), new(Defender, 5)));

        // Act
        await Profiles.SaveAsync(new ProfileInput("Sam", "football", Defender));

        // Assert
        var own = (await Players.ListAsync()).Single(player => player.ProfileId is not null);
        own.PreferredPositionCode.Should().Be(Defender);
        own.Positions.Select(position => (position.Code, position.Rating))
            .Should().Equal((Defender, 5), (Keeper, 4));
    }

    [Fact]
    public async Task Positions_survive_a_backup_round_trip()
    {
        // Arrange
        var added = await Players.AddAsync(InputWith(new(Defender, 4), new(Striker, 2)));
        var backup = _app.GetRequiredService<BackupService>();
        using var otherDevice = MatchTestHost.Create(new FakeClock());

        // Act
        var file = await backup.ExportAsync();
        var content = BackupCodec.Read(file.Content).Content!;
        await otherDevice.GetRequiredService<BackupService>().ImportAsync(content, ImportMode.Replace);

        // Assert
        var restored = await otherDevice.GetRequiredService<PlayerService>().FindAsync(added.Id);
        restored!.Positions.Select(position => (position.Code, position.Rating))
            .Should().Equal((Defender, 4), (Striker, 2));
    }
}
