using AwesomeAssertions;

namespace AlFariq.Domain.Tests;

public class InvitationRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static CreateInvitationRequest Valid() =>
        new(InvitationTarget.Team, Guid.NewGuid(), "Les Aigles", null, null, 5, 7);

    [Fact]
    public void Tokens_are_long_unique_and_url_safe()
    {
        // Arrange
        var tokens = Enumerable.Range(0, 200).Select(_ => InvitationRules.NewToken()).ToList();

        // Act
        var distinct = tokens.Distinct().Count();

        // Assert
        distinct.Should().Be(200);
        tokens.Should().OnlyContain(token => InvitationRules.LooksLikeToken(token));
        tokens.Should().OnlyContain(token => token.Length == InvitationRules.TokenLength);
    }

    [Fact]
    public void The_hash_is_stable_hexadecimal_and_does_not_contain_the_token()
    {
        // Arrange
        var token = InvitationRules.NewToken();

        // Act
        var first = InvitationRules.HashToken(token);
        var second = InvitationRules.HashToken(token);

        // Assert
        first.Should().Be(second);
        first.Should().HaveLength(64).And.MatchRegex("^[0-9a-f]+$");
        first.Should().NotContain(token);
        InvitationRules.HashToken(token + "x").Should().NotBe(first);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("abc", false)]
    [InlineData("0123456789012345678901234567890123456789012", true)]
    [InlineData("0123456789012345678901234567890123456789 12", false)]
    [InlineData("0123456789012345678901234567890123456789+12", false)]
    public void Only_the_shape_of_a_token_is_accepted(string? text, bool expected)
    {
        // Arrange
        // Act
        var result = InvitationRules.LooksLikeToken(text);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void Revoked_wins_over_expired_and_expired_over_full()
    {
        // Arrange
        var expired = Now.AddMinutes(-1);
        var later = Now.AddDays(1);

        // Act
        var revoked = InvitationRules.StatusOf(Now, expired, Now.AddDays(-1), 5, 5);
        var timeUp = InvitationRules.StatusOf(Now, expired, null, 5, 5);
        var full = InvitationRules.StatusOf(Now, later, null, 5, 5);
        var active = InvitationRules.StatusOf(Now, later, null, 4, 5);

        // Assert
        revoked.Should().Be(InvitationStatus.Revoked);
        timeUp.Should().Be(InvitationStatus.Expired);
        full.Should().Be(InvitationStatus.Full);
        active.Should().Be(InvitationStatus.Active);
    }

    [Fact]
    public void A_link_expires_exactly_at_its_expiry_instant()
    {
        // Arrange
        var expiry = Now.AddDays(7);

        // Act
        var before = InvitationRules.StatusOf(expiry.AddTicks(-1), expiry, null, 0, 5);
        var at = InvitationRules.StatusOf(expiry, expiry, null, 0, 5);

        // Assert
        before.Should().Be(InvitationStatus.Active);
        at.Should().Be(InvitationStatus.Expired);
    }

    [Fact]
    public void A_valid_request_has_no_problem()
    {
        // Arrange
        var request = Valid();

        // Act
        var problem = InvitationRules.Validate(request);

        // Assert
        problem.Should().BeNull();
    }

    [Theory]
    [InlineData(0, 7)]
    [InlineData(201, 7)]
    [InlineData(5, 0)]
    [InlineData(5, 31)]
    public void Places_and_duration_stay_within_their_limits(int places, int days)
    {
        // Arrange
        var request = Valid() with { MaxUses = places, ValidityDays = days };

        // Act
        var problem = InvitationRules.Validate(request);

        // Assert
        problem.Should().NotBeNull();
    }

    [Fact]
    public void The_target_title_and_location_are_checked()
    {
        // Arrange
        var empty = Valid() with { TargetId = Guid.Empty };
        var longTitle = Valid() with { Title = new string('x', InvitationRules.MaxTitleLength + 1) };
        var longPlace = Valid() with { Location = new string('x', InvitationRules.MaxLocationLength + 1) };
        var unknown = Valid() with { Target = (InvitationTarget)42 };

        // Act
        var problems = new[] { empty, longTitle, longPlace, unknown }.Select(InvitationRules.Validate).ToList();

        // Assert
        problems.Should().OnlyContain(problem => problem != null);
    }

    [Theory]
    [InlineData("  Sami   Ben  ", "Sami Ben")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void The_display_name_is_cleaned(string? name, string expected)
    {
        // Arrange
        // Act
        var cleaned = InvitationRules.CleanDisplayName(name);

        // Assert
        cleaned.Should().Be(expected);
    }
}
