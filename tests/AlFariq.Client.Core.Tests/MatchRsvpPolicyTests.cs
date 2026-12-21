using AlFariq.Application;
using AlFariq.Domain;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-027 : les réglages des réponses d'un match, côté organisateur.</summary>
public sealed class MatchRsvpPolicyTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 24);
    private static readonly TimeOnly Evening = new(20, 0);

    private readonly ServiceProvider _app = MatchTestHost.Create(new FakeClock());

    private MatchService Matches => _app.GetRequiredService<MatchService>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task A_new_match_asks_for_a_confirmation_a_day_before_and_hides_answers_from_guests()
    {
        // Arrange
        var created = await Matches.CreateAsync(new MatchInput(Day, Evening, 5));

        // Act
        var stored = await Matches.FindAsync(created.Id);

        // Assert
        stored!.MaybeHoursBefore.Should().Be(24);
        stored.MaybeAction.Should().Be(MaybeAction.Remind);
        stored.ShowAnswers.Should().BeFalse();
    }

    [Fact]
    public async Task The_organizer_can_change_the_deadline_the_action_and_the_visibility()
    {
        // Arrange
        var created = await Matches.CreateAsync(new MatchInput(Day, Evening, 5));

        // Act
        await Matches.SetRsvpPolicyAsync(created.Id, 6, MaybeAction.Remove, showAnswers: true);

        // Assert
        var stored = await Matches.FindAsync(created.Id);
        stored!.MaybeHoursBefore.Should().Be(6);
        stored.MaybeAction.Should().Be(MaybeAction.Remove);
        stored.ShowAnswers.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(169)]
    public async Task A_deadline_out_of_limits_is_refused(int hours)
    {
        // Arrange
        var created = await Matches.CreateAsync(new MatchInput(Day, Evening, 5));

        // Act
        var change = () => Matches.SetRsvpPolicyAsync(created.Id, hours, MaybeAction.Remind, false);

        // Assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(change);
    }

    [Fact]
    public async Task The_published_copy_carries_the_policy()
    {
        // Arrange
        var created = await Matches.CreateAsync(new MatchInput(Day, Evening, 5));
        await Matches.SetRsvpPolicyAsync(created.Id, 12, MaybeAction.None, showAnswers: true);
        var lineup = await _app.GetRequiredService<LineupService>().GetAsync(created.Id);

        // Act
        var snapshot = TeamSnapshotBuilder.Build(lineup!);

        // Assert
        snapshot.MaybeHoursBefore.Should().Be(12);
        snapshot.MaybeAction.Should().Be(MaybeAction.None);
        snapshot.ShowAnswers.Should().BeTrue();
        SharedMatchRules.Validate(snapshot).Should().BeNull();
    }
}
