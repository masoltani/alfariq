using AlFariq.Domain.Players;

using AutoFixture;

using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>Attribution des postes selon les notes (US-049).</summary>
public sealed class FormationRatingsTests
{
    private const string Keeper = "football.goalkeeper";
    private const string Defender = "football.defender";
    private const string LeftBack = "football.left_back";
    private const string Midfielder = "football.midfielder";
    private const string Forward = "football.forward";

    private readonly Fixture _fixture = new();

    // 2-1-1 : gardien (0), deux défenseurs (1, 2), milieu (3), attaquant (4).
    private static Formation FiveASide => FormationCatalog.Find("football", 5, "2-1-1")!;

    private SlotCandidate Candidate(bool onPitch, params PlayerPosition[] ratings) =>
        new(_fixture.Create<Guid>(), null, onPitch, ratings);

    private static string PositionOf(Formation formation, IReadOnlyDictionary<Guid, int> placed, SlotCandidate who) =>
        formation.Slots[placed[who.PlayerId]].PositionCode;

    [Theory]
    [InlineData(LeftBack, 4, "football.left_back", 4)]
    [InlineData(Defender, 5, "football.left_back", 4)]
    [InlineData(Defender, 1, "football.left_back", 1)]
    [InlineData("football.right_back", 5, "football.left_back", 4)]
    [InlineData(Forward, 5, "football.left_back", 0)]
    public void A_slot_rates_a_position_by_exact_match_or_one_point_less_for_the_same_family(
        string positionCode, int rating, string slotCode, int expected)
    {
        // Arrange
        var slot = new FormationSlot(0, slotCode);
        var ratings = new[] { new PlayerPosition(positionCode, rating) };

        // Act
        var result = slot.RatingFor(ratings);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void A_slot_keeps_the_best_of_the_exact_and_the_neighbour_positions()
    {
        // Arrange
        var slot = new FormationSlot(0, LeftBack);
        var ratings = new[] { new PlayerPosition(LeftBack, 2), new PlayerPosition(Defender, 5) };

        // Act
        var result = slot.RatingFor(ratings);

        // Assert
        result.Should().Be(4);
    }

    [Fact]
    public void Players_are_placed_for_the_best_total_not_one_after_the_other()
    {
        // Arrange
        var formation = FiveASide;
        var keeper = Candidate(false, new PlayerPosition(Keeper, 5));
        var firstDefender = Candidate(false, new PlayerPosition(Defender, 3));
        var secondDefender = Candidate(false, new PlayerPosition(Defender, 3));
        var versatile = Candidate(false, new PlayerPosition(Forward, 5), new PlayerPosition(Midfielder, 5));
        var midfielder = Candidate(false, new PlayerPosition(Midfielder, 4), new PlayerPosition(Forward, 3));

        // Act
        var placed = formation.Distribute([versatile, keeper, firstDefender, secondDefender, midfielder]);

        // Assert
        PositionOf(formation, placed, versatile).Should().Be(Forward);
        PositionOf(formation, placed, midfielder).Should().Be(Midfielder);
        placed.Should().HaveCount(5);
    }

    [Fact]
    public void Nobody_becomes_goalkeeper_without_the_goalkeeper_position()
    {
        // Arrange
        var formation = FiveASide;
        var players = Enumerable.Range(0, 4).Select(_ => Candidate(false, new(Defender, 5), new(Forward, 5))).ToList();

        // Act
        var placed = formation.Distribute(players);

        // Assert
        placed.Values.Should().NotContain(0);
        placed.Should().HaveCount(3);
    }

    [Fact]
    public void A_slot_nobody_fits_stays_free()
    {
        // Arrange
        var formation = FiveASide;
        var defenders = new[] { Candidate(false, new PlayerPosition(Defender, 4)), Candidate(false, new PlayerPosition(Defender, 2)) };

        // Act
        var placed = formation.Distribute(defenders);

        // Assert
        placed.Values.Should().BeEquivalentTo([1, 2]);
    }

    [Fact]
    public void On_equal_ratings_the_player_already_on_the_pitch_keeps_the_place()
    {
        // Arrange
        var formation = FiveASide;
        var listedFirst = Candidate(false, new PlayerPosition(Forward, 4));
        var onPitch = Candidate(true, new PlayerPosition(Forward, 4));

        // Act
        var placed = formation.Distribute([listedFirst, onPitch]);

        // Assert
        placed.Should().ContainKey(onPitch.PlayerId).And.NotContainKey(listedFirst.PlayerId);
    }

    [Fact]
    public void On_equal_ratings_and_situation_the_list_order_decides()
    {
        // Arrange
        var formation = FiveASide;
        var first = Candidate(false, new PlayerPosition(Forward, 4));
        var second = Candidate(false, new PlayerPosition(Forward, 4));

        // Act
        var placed = formation.Distribute([first, second]);

        // Assert
        placed.Should().ContainKey(first.PlayerId).And.NotContainKey(second.PlayerId);
    }

    [Fact]
    public void The_same_data_always_gives_the_same_result()
    {
        // Arrange
        var formation = FiveASide;
        var players = new[]
        {
            Candidate(false, new PlayerPosition(Keeper, 3)), Candidate(true, new PlayerPosition(Defender, 3), new PlayerPosition(Midfielder, 3)),
            Candidate(false, new PlayerPosition(Defender, 3), new PlayerPosition(Midfielder, 3)), Candidate(false, new PlayerPosition(Midfielder, 3)),
            Candidate(true, new PlayerPosition(Forward, 3), new PlayerPosition(Midfielder, 3)),
        };

        // Act
        var first = formation.Distribute(players);
        var second = formation.Distribute(players);

        // Assert
        second.Should().BeEquivalentTo(first);
    }

    [Fact]
    public void A_player_already_on_the_pitch_without_rating_keeps_a_free_place_outside_the_goal()
    {
        // Arrange
        var formation = FiveASide;
        var keeper = Candidate(false, new PlayerPosition(Keeper, 4));
        var unrated = Candidate(true);

        // Act
        var placed = formation.Distribute([keeper, unrated]);

        // Assert
        placed[keeper.PlayerId].Should().Be(0);
        placed[unrated.PlayerId].Should().NotBe(0);
    }

    [Fact]
    public void A_player_off_the_pitch_without_rating_is_not_placed()
    {
        // Arrange
        var formation = FiveASide;
        var unrated = Candidate(false);

        // Act
        var placed = formation.Distribute([unrated]);

        // Assert
        placed.Should().BeEmpty();
    }
}
