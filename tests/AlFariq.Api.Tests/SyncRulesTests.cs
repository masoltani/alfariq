using AlFariq.Domain;

namespace AlFariq.Api.Tests;

public class SyncRulesTests
{
    private static readonly DateTimeOffset Earlier = SyncSamples.Now.AddHours(-2);
    private static readonly DateTimeOffset Later = SyncSamples.Now.AddHours(-1);

    private readonly Guid _id = Guid.NewGuid();

    [Fact]
    public void A_new_entity_is_applied_as_sent()
    {
        // Arrange
        var change = SyncSamples.Change(_id, Earlier);

        // Act
        var decision = SyncRules.Decide(change, null, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Applied);
        decision.Store!.UpdatedAt.Should().Be(Earlier);
        decision.Store.Id.Should().Be(_id);
        decision.Discarded.Should().BeNull();
    }

    [Fact]
    public void A_newer_change_made_knowing_the_server_version_is_applied_without_conflict()
    {
        // Arrange
        var existing = SyncSamples.Record(_id, Earlier);
        var change = SyncSamples.Change(_id, Later, "Karim", known: Earlier);

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Applied);
        decision.Store!.UpdatedAt.Should().Be(Later);
        decision.Discarded.Should().BeNull();
    }

    [Fact]
    public void A_newer_change_made_without_knowing_the_server_version_is_applied_and_the_old_one_journaled()
    {
        // Arrange
        var existing = SyncSamples.Record(_id, Earlier, "Ali");
        var change = SyncSamples.Change(_id, Later, "Karim", known: null);

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Applied);
        decision.Discarded.Should().NotBeNull();
        decision.Discarded!.IncomingKept.Should().BeTrue();
        decision.Discarded.UpdatedAt.Should().Be(Earlier);
        SyncSamples.Name(decision.Discarded.Payload).Should().Be("Ali");
    }

    [Fact]
    public void An_older_change_loses_and_is_journaled()
    {
        // Arrange
        var existing = SyncSamples.Record(_id, Later, "Karim");
        var change = SyncSamples.Change(_id, Earlier, "Ali", known: Earlier);

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Superseded);
        decision.Store.Should().BeNull();
        decision.Discarded!.IncomingKept.Should().BeFalse();
        decision.Discarded.UpdatedAt.Should().Be(Earlier);
        SyncSamples.Name(decision.Discarded.Payload).Should().Be("Ali");
    }

    [Fact]
    public void Replaying_the_same_change_is_a_duplicate_and_writes_nothing()
    {
        // Arrange
        var existing = SyncSamples.Record(_id, Earlier, "Ali");
        var change = SyncSamples.Change(_id, Earlier, "Ali", known: null);

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Duplicate);
        decision.Store.Should().BeNull();
        decision.Discarded.Should().BeNull();
    }

    [Fact]
    public void The_same_date_with_different_content_keeps_the_server_version()
    {
        // Arrange
        var existing = SyncSamples.Record(_id, Earlier, "Ali");
        var change = SyncSamples.Change(_id, Earlier, "Karim");

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Superseded);
        decision.Store.Should().BeNull();
        decision.Discarded!.IncomingKept.Should().BeFalse();
    }

    [Fact]
    public void A_logical_deletion_is_a_change_like_any_other()
    {
        // Arrange
        var existing = SyncSamples.Record(_id, Earlier);
        var change = SyncSamples.Change(_id, Later, known: Earlier, deletedAt: Later);

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Applied);
        decision.Store!.DeletedAt.Should().Be(Later);
    }

    [Fact]
    public void A_date_a_little_ahead_is_tolerated()
    {
        // Arrange
        var change = SyncSamples.Change(_id, SyncSamples.Now.AddMinutes(4));

        // Act
        var decision = SyncRules.Decide(change, null, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Applied);
        decision.Store!.UpdatedAt.Should().Be(SyncSamples.Now.AddMinutes(4));
    }

    [Fact]
    public void A_date_far_ahead_is_brought_back_to_the_server_time_in_the_dates_and_the_content()
    {
        // Arrange
        var change = SyncSamples.Change(_id, SyncSamples.Now.AddDays(30));

        // Act
        var decision = SyncRules.Decide(change, null, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Superseded, "l'appareil doit adopter la version corrigée");
        decision.Store!.UpdatedAt.Should().Be(SyncSamples.Now);
        decision.Store.Payload.GetProperty("updatedAt").GetDateTimeOffset().Should().Be(SyncSamples.Now);
    }

    [Fact]
    public void Dates_are_compared_to_the_microsecond_like_the_database()
    {
        // Arrange: la base a tronqué la date de la colonne, mais le contenu garde celle de l'appareil.
        var sent = Earlier.AddTicks(7);
        var existing = new SyncRecord(
            SyncStores.Players, _id, Earlier, null, SyncSamples.Payload(_id, sent), Version: 1);
        var change = SyncSamples.Change(_id, sent, known: Earlier);

        // Act
        var decision = SyncRules.Decide(change, existing, SyncSamples.Now);

        // Assert
        decision.Outcome.Should().Be(SyncOutcome.Duplicate, "moins d'une microseconde n'est pas une modification");
    }
}
