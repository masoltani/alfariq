using AlFariq.Client.Core.Storage;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public sealed class SyncStoresTests
{
    [Fact]
    public void The_synchronized_stores_are_exactly_the_entity_stores_of_the_local_schema()
    {
        // Arrange
        var entityStores = LocalSchema.Migrations
            .SelectMany(migration => migration.CreateStores)
            .Select(store => store.Name)
            .Where(name => name != LocalSchema.MetaStore);

        // Act
        var synchronized = SyncStores.All;

        // Assert
        synchronized.Should().BeEquivalentTo(entityStores, "un nouveau type d'entité doit être synchronisé");
    }

    [Theory]
    [InlineData("players", true)]
    [InlineData("meta", false)]
    [InlineData("secrets", false)]
    [InlineData(null, false)]
    public void Only_entity_stores_are_known(string? store, bool expected)
    {
        // Act
        var known = SyncStores.IsKnown(store);

        // Assert
        known.Should().Be(expected);
    }
}

public sealed class SyncTimeTests
{
    [Fact]
    public void A_date_is_truncated_to_the_microsecond_and_keeps_its_offset()
    {
        // Arrange
        var date = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.FromHours(1)).AddTicks(17);

        // Act
        var normalized = SyncTime.Normalize(date);

        // Assert
        normalized.Ticks.Should().Be(date.Ticks - 7);
        normalized.Offset.Should().Be(date.Offset);
    }

    [Fact]
    public void A_date_already_at_the_microsecond_is_unchanged()
    {
        // Arrange
        var date = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero).AddTicks(30);

        // Act
        var normalized = SyncTime.Normalize(date);

        // Assert
        normalized.Should().Be(date);
    }

    [Fact]
    public void No_date_stays_no_date()
    {
        // Act
        var normalized = SyncTime.Normalize((DateTimeOffset?)null);

        // Assert
        normalized.Should().BeNull();
    }
}

public sealed class SyncOptionsTests
{
    [Theory]
    [InlineData("https://alfariq-api-test.onrender.com", "https://alfariq-api-test.onrender.com/sync")]
    [InlineData("https://alfariq-api-test.onrender.com/", "https://alfariq-api-test.onrender.com/sync")]
    [InlineData("  http://localhost:5000  ", "http://localhost:5000/sync")]
    public void A_valid_address_gives_the_sync_endpoint(string address, string expected)
    {
        // Arrange
        var options = new SyncOptions { ApiUrl = address };

        // Act
        var endpoint = options.Endpoint("sync");

        // Assert
        options.IsConfigured.Should().BeTrue();
        endpoint.ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("alfariq-api.onrender.com")]
    [InlineData("ftp://alfariq.example")]
    public void An_absent_or_invalid_address_means_not_configured(string? address)
    {
        // Arrange
        var options = new SyncOptions { ApiUrl = address };

        // Act
        var configured = options.IsConfigured;

        // Assert
        configured.Should().BeFalse();
    }
}
