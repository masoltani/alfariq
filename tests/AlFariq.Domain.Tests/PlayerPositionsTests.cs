using AlFariq.Domain.Players;

using AutoFixture;

using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>Postes favoris notés d'un joueur (US-048).</summary>
public sealed class PlayerPositionsTests
{
    private const string Keeper = "football.goalkeeper";
    private const string Defender = "football.defender";
    private const string Striker = "football.striker";

    private readonly Fixture _fixture = new();

    [Fact]
    public void A_player_without_any_position_has_no_rated_position()
    {
        // Arrange
        var player = new Player { Name = _fixture.Create<string>() };

        // Act
        var positions = player.GetRatedPositions();

        // Assert
        positions.Should().BeEmpty();
    }

    [Fact]
    public void A_player_saved_before_ratings_existed_has_their_position_rated_three()
    {
        // Arrange
        var player = new Player { Name = _fixture.Create<string>(), PreferredPositionCode = Defender };

        // Act
        var positions = player.GetRatedPositions();

        // Assert
        positions.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new PlayerPosition(Defender, PlayerPosition.DefaultRating));
    }

    [Fact]
    public void The_first_position_becomes_the_main_one()
    {
        // Arrange
        var player = new Player();
        var positions = new[] { new PlayerPosition(Striker, 5), new PlayerPosition(Defender, 2) };

        // Act
        player.SetPositions(positions);

        // Assert
        player.PreferredPositionCode.Should().Be(Striker);
        player.GetRatedPositions().Select(position => position.Rating).Should().Equal(5, 2);
    }

    [Fact]
    public void Removing_every_position_clears_the_main_one()
    {
        // Arrange
        var player = new Player();
        player.SetPositions([new PlayerPosition(Keeper, 4)]);

        // Act
        player.SetPositions([]);

        // Assert
        player.PreferredPositionCode.Should().BeNull();
        player.GetRatedPositions().Should().BeEmpty();
    }

    [Fact]
    public void An_existing_position_moved_to_the_front_keeps_its_rating()
    {
        // Arrange
        var player = new Player();
        player.SetPositions([new PlayerPosition(Keeper, 4), new PlayerPosition(Defender, 5)]);

        // Act
        player.MakeMainPosition(Defender);

        // Assert
        player.GetRatedPositions().Select(position => (position.Code, position.Rating))
            .Should().Equal((Defender, 5), (Keeper, 4));
        player.PreferredPositionCode.Should().Be(Defender);
    }

    [Fact]
    public void A_new_main_position_is_rated_three_and_pushes_the_last_one_out_when_the_list_is_full()
    {
        // Arrange
        var player = new Player();
        var full = SportCatalog.Default.PositionCodes.Where(code => code != Striker).Take(Player.MaxPositions);
        player.SetPositions(full.Select(code => new PlayerPosition(code, 1)));
        var last = player.Positions[^1].Code;

        // Act
        player.MakeMainPosition(Striker);

        // Assert
        player.Positions.Should().HaveCount(Player.MaxPositions);
        player.Positions[0].Should().BeEquivalentTo(new PlayerPosition(Striker, PlayerPosition.DefaultRating));
        player.Positions.Select(position => position.Code).Should().NotContain(last);
    }

    [Fact]
    public void Without_a_profile_position_a_player_without_list_loses_the_old_position()
    {
        // Arrange
        var player = new Player { PreferredPositionCode = Defender };

        // Act
        player.MakeMainPosition(null);

        // Assert
        player.PreferredPositionCode.Should().BeNull();
    }

    [Fact]
    public void Without_a_profile_position_a_typed_list_is_kept()
    {
        // Arrange
        var player = new Player();
        player.SetPositions([new PlayerPosition(Keeper, 4), new PlayerPosition(Defender, 2)]);

        // Act
        player.MakeMainPosition(null);

        // Assert
        player.Positions.Should().HaveCount(2);
        player.PreferredPositionCode.Should().Be(Keeper);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void A_rating_goes_from_one_to_five(int rating, bool expected)
    {
        // Arrange & Act
        var valid = PlayerPosition.IsValidRating(rating);

        // Assert
        valid.Should().Be(expected);
    }
}
