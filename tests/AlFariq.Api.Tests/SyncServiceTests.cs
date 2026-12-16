using AlFariq.Domain;
using AlFariq.Infrastructure;

using Microsoft.Extensions.Logging.Abstractions;

namespace AlFariq.Api.Tests;

public class SyncServiceTests
{
    private static readonly DateTimeOffset T1 = SyncSamples.Now.AddHours(-3);
    private static readonly DateTimeOffset T2 = SyncSamples.Now.AddHours(-2);
    private static readonly DateTimeOffset T3 = SyncSamples.Now.AddHours(-1);

    private readonly InMemorySyncStore _store = new();
    private readonly SyncService _service;
    private readonly Guid _user = Guid.NewGuid();

    public SyncServiceTests() =>
        _service = new SyncService(_store, new FixedClock(), NullLogger<SyncService>.Instance);

    private Task<SyncResponse> SyncAsync(SyncRequest request, Guid? user = null) =>
        _service.SyncAsync(user ?? _user, request, CancellationToken.None);

    [Fact]
    public async Task A_change_is_stored_with_a_version_and_acknowledged()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        var response = await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(id, T1)));

        // Assert
        response.Results.Should().ContainSingle().Which.Outcome.Should().Be(SyncOutcome.Applied);
        _store.Get(_user, SyncStores.Players, id)!.Version.Should().Be(1);
        _store.Commits.Should().Be(1);
    }

    [Fact]
    public async Task Replaying_a_request_creates_no_duplicate_and_no_new_version()
    {
        // Arrange
        var id = Guid.NewGuid();
        var request = SyncSamples.Request("phone", 0, SyncSamples.Change(id, T1));
        await SyncAsync(request);

        // Act
        var replay = await SyncAsync(request);

        // Assert
        replay.Results.Should().ContainSingle().Which.Outcome.Should().Be(SyncOutcome.Duplicate);
        _store.Count(_user).Should().Be(1);
        _store.LastVersion(_user).Should().Be(1);
        _store.Conflicts.Should().BeEmpty();
    }

    [Fact]
    public async Task Changes_get_increasing_versions_in_the_order_sent()
    {
        // Arrange
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        // Act
        var response = await SyncAsync(
            SyncSamples.Request("phone", 0, SyncSamples.Change(first, T1), SyncSamples.Change(second, T2)));

        // Assert
        response.Changes.Select(record => record.Id).Should().Equal(first, second);
        response.Changes.Select(record => record.Version).Should().Equal(1, 2);
        response.Cursor.Should().Be(2);
    }

    [Fact]
    public async Task A_device_receives_what_another_device_sent()
    {
        // Arrange
        var id = Guid.NewGuid();
        await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(id, T1, "Ali")));

        // Act
        var response = await SyncAsync(SyncSamples.Request("laptop", 0));

        // Assert
        response.Changes.Should().ContainSingle();
        SyncSamples.Name(response.Changes[0].Payload).Should().Be("Ali");
        response.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task Only_records_after_the_cursor_are_returned()
    {
        // Arrange
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(first, T1), SyncSamples.Change(second, T2)));

        // Act
        var response = await SyncAsync(SyncSamples.Request("laptop", 1));

        // Assert
        response.Changes.Select(record => record.Id).Should().Equal(second);
        response.Cursor.Should().Be(2);
    }

    [Fact]
    public async Task Accounts_never_see_each_others_data()
    {
        // Arrange
        var other = Guid.NewGuid();
        await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(Guid.NewGuid(), T1)));

        // Act
        var response = await SyncAsync(SyncSamples.Request("phone", 0), other);

        // Assert
        response.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_logical_deletion_reaches_the_other_devices()
    {
        // Arrange
        var id = Guid.NewGuid();
        await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(id, T1)));
        await SyncAsync(SyncSamples.Request("phone", 1, SyncSamples.Change(id, T2, known: T1, deletedAt: T2)));

        // Act
        var response = await SyncAsync(SyncSamples.Request("laptop", 1));

        // Assert
        response.Changes.Should().ContainSingle().Which.DeletedAt.Should().Be(T2);
    }

    [Fact]
    public async Task Two_devices_editing_the_same_entity_keep_the_latest_and_journal_the_other()
    {
        // Arrange: le téléphone et l'ordinateur partent tous deux de la version T1.
        var id = Guid.NewGuid();
        await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(id, T1, "Ali")));
        await SyncAsync(SyncSamples.Request("phone", 1, SyncSamples.Change(id, T3, "Karim", known: T1)));

        // Act: l'ordinateur envoie sa modification, plus ancienne, sans connaître celle du téléphone.
        var response = await SyncAsync(SyncSamples.Request("laptop", 1, SyncSamples.Change(id, T2, "Sami", known: T1)));

        // Assert
        var result = response.Results.Should().ContainSingle().Subject;
        result.Outcome.Should().Be(SyncOutcome.Superseded);
        SyncSamples.Name(result.Current!.Payload).Should().Be("Karim");
        SyncSamples.Name(_store.Get(_user, SyncStores.Players, id)!.Payload).Should().Be("Karim");

        var conflict = _store.Conflicts.Should().ContainSingle().Subject;
        conflict.Kept.Should().Be(SyncConflict.KeptStored);
        conflict.DeviceId.Should().Be("laptop");
        conflict.DiscardedUpdatedAt.Should().Be(T2);
        SyncSamples.Name(conflict.DiscardedPayload).Should().Be("Sami");
    }

    [Fact]
    public async Task A_more_recent_change_from_an_unaware_device_wins_and_the_old_version_is_journaled()
    {
        // Arrange
        var id = Guid.NewGuid();
        await SyncAsync(SyncSamples.Request("phone", 0, SyncSamples.Change(id, T1, "Ali")));

        // Act
        var response = await SyncAsync(SyncSamples.Request("laptop", 0, SyncSamples.Change(id, T2, "Sami")));

        // Assert
        response.Results.Should().ContainSingle().Which.Outcome.Should().Be(SyncOutcome.Applied);
        var conflict = _store.Conflicts.Should().ContainSingle().Subject;
        conflict.Kept.Should().Be(SyncConflict.KeptIncoming);
        SyncSamples.Name(conflict.DiscardedPayload).Should().Be("Ali");
    }

    [Fact]
    public async Task A_cursor_ahead_of_the_server_restarts_from_the_beginning()
    {
        // Arrange: le serveur a été vidé ou restauré, l'appareil croit être à la version 40.
        var id = Guid.NewGuid();
        _store.Seed(_user, SyncSamples.Record(id, T1, version: 3));

        // Act
        var response = await SyncAsync(SyncSamples.Request("phone", 40));

        // Assert
        response.Reset.Should().BeTrue();
        response.Changes.Should().ContainSingle().Which.Id.Should().Be(id);
        response.Cursor.Should().Be(3);
    }

    [Fact]
    public async Task A_large_backlog_is_returned_page_by_page()
    {
        // Arrange
        for (var i = 1; i <= SyncService.PageSize + 1; i++)
        {
            _store.Seed(_user, SyncSamples.Record(Guid.NewGuid(), T1, version: i));
        }

        // Act
        var first = await SyncAsync(SyncSamples.Request("phone", 0));
        var second = await SyncAsync(SyncSamples.Request("phone", first.Cursor));

        // Assert
        first.Changes.Should().HaveCount(SyncService.PageSize);
        first.HasMore.Should().BeTrue();
        second.Changes.Should().ContainSingle();
        second.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task Asking_without_changes_opens_no_write()
    {
        // Act
        await SyncAsync(SyncSamples.Request("phone", 0));

        // Assert
        _store.Writes.Should().Be(0);
    }

    [Fact]
    public async Task An_unknown_store_is_refused()
    {
        // Arrange
        var change = SyncSamples.Change(Guid.NewGuid(), T1, store: "secrets");

        // Act
        var act = () => SyncAsync(SyncSamples.Request("phone", 0, change));

        // Assert
        await act.Should().ThrowAsync<SyncRequestException>();
        _store.Writes.Should().Be(0);
    }

    [Fact]
    public async Task A_payload_that_names_another_identifier_is_refused()
    {
        // Arrange
        var id = Guid.NewGuid();
        var change = SyncSamples.Change(id, T1) with { Payload = SyncSamples.Payload(Guid.NewGuid(), T1) };

        // Act
        var act = () => SyncAsync(SyncSamples.Request("phone", 0, change));

        // Assert
        await act.Should().ThrowAsync<SyncRequestException>();
    }

    [Fact]
    public async Task Too_many_changes_are_refused()
    {
        // Arrange
        var changes = Enumerable.Range(0, SyncService.MaxChanges + 1)
            .Select(_ => SyncSamples.Change(Guid.NewGuid(), T1))
            .ToArray();

        // Act
        var act = () => SyncAsync(SyncSamples.Request("phone", 0, changes));

        // Assert
        await act.Should().ThrowAsync<SyncRequestException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_request_without_a_device_is_refused(string device)
    {
        // Act
        var act = () => SyncAsync(SyncSamples.Request(device, 0));

        // Assert
        await act.Should().ThrowAsync<SyncRequestException>();
    }
}
