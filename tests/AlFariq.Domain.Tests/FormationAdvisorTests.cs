using AlFariq.Domain.Players;

using AutoFixture;

using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

/// <summary>Classement des formations selon les notes (US-066).</summary>
public sealed class FormationAdvisorTests
{
    private const string Keeper = "football.goalkeeper";
    private const string Defender = "football.defender";
    private const string Midfielder = "football.midfielder";

    private readonly Fixture _fixture = new();

    private static IReadOnlyList<Formation> FiveASide => FormationCatalog.For("football", 5);

    private SlotCandidate Candidate(params PlayerPosition[] ratings) =>
        new(_fixture.Create<Guid>(), null, false, ratings);

    [Fact]
    public void Without_any_rated_position_nothing_is_recommended_and_the_catalogue_order_stays()
    {
        // Arrange
        var team = new[] { Candidate(), Candidate() };

        // Act
        var ranking = FormationAdvisor.Rank(FiveASide, team);

        // Assert
        ranking.Recommended.Should().BeNull();
        ranking.Fits.Select(fit => fit.Formation.Code).Should().Equal(FiveASide.Select(formation => formation.Code));
    }

    [Fact]
    public void The_formation_with_the_best_total_comes_first_and_is_recommended()
    {
        // Arrange
        var team = new[] { Candidate(new PlayerPosition(Keeper, 5)), Candidate(new PlayerPosition(Defender, 5)), Candidate(new PlayerPosition(Defender, 5)) };

        // Act
        var ranking = FormationAdvisor.Rank(FiveASide, team);

        // Assert
        ranking.Recommended!.Formation.Code.Should().Be("2-1-1");
        ranking.Recommended.Total.Should().Be(15);
        ranking.Recommended.Max.Should().Be(5 * PlayerPosition.MaxRating);
        ranking.Fits.Should().BeInDescendingOrder(fit => fit.Total);
    }

    [Fact]
    public void Slots_nobody_can_fill_count_for_zero()
    {
        // Arrange
        var team = new[] { Candidate(new PlayerPosition(Defender, 5)), Candidate(new PlayerPosition(Defender, 5)) };

        // Act
        var ranking = FormationAdvisor.Rank(FiveASide, team);

        // Assert
        ranking.Fits.Single(fit => fit.Formation.Code == "1-2-1").Total.Should().Be(5);
        ranking.Fits.Single(fit => fit.Formation.Code == "2-1-1").Total.Should().Be(10);
    }

    [Fact]
    public void Formations_with_the_same_total_keep_the_catalogue_order()
    {
        // Arrange
        var team = new[] { Candidate(new PlayerPosition(Defender, 5)), Candidate(new PlayerPosition(Defender, 5)) };

        // Act
        var ranking = FormationAdvisor.Rank(FiveASide, team);

        // Assert
        ranking.Fits.Select(fit => fit.Formation.Code).Should().Equal("2-1-1", "2-2-1", "1-2-1");
    }

    [Fact]
    public void A_neighbour_position_counts_one_point_less()
    {
        // Arrange
        var team = new[] { Candidate(new PlayerPosition(Midfielder, 5)), Candidate(new PlayerPosition(Midfielder, 5)) };

        // Act
        var ranking = FormationAdvisor.Rank(FiveASide, team);

        // Assert
        ranking.Fits.Single(fit => fit.Formation.Code == "1-2-1").Total.Should().Be(8);
        ranking.Fits.Single(fit => fit.Formation.Code == "2-2-1").Total.Should().Be(10);
        ranking.Recommended!.Formation.Code.Should().Be("2-2-1");
    }

    [Fact]
    public void The_total_is_the_sum_of_the_ratings_of_the_placement()
    {
        // Arrange
        var formation = FormationCatalog.Find("football", 11, "4-4-2")!;
        var team = new[] { Candidate(new PlayerPosition(Keeper, 4)), Candidate(new PlayerPosition("football.striker", 3)) };

        // Act
        var total = formation.RatingTotal(team);

        // Assert
        total.Should().Be(7);
    }
}
