using System.Net;
using AlFariq.Application.Sync;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AwesomeAssertions;
using static AlFariq.Client.Core.Tests.SyncHarness;

namespace AlFariq.Client.Core.Tests;

public sealed class SyncServiceTests
{
    [Fact]
    public async Task Pending_changes_are_sent_oldest_first_with_the_account_token()
    {
        // Arrange
        using var host = new SyncHarness();
        Guid newest = Guid.NewGuid(), oldest = Guid.NewGuid(), middle = Guid.NewGuid();
        await host.PutAsync(newest, T3);
        await host.PutAsync(oldest, T1);
        await host.PutAsync(middle, T2);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Handler.Requests.Should().ContainSingle().Which.Bearer.Should().Be("token");
        host.Request().Changes.Select(change => change.Id).Should().Equal(oldest, middle, newest);
        host.Service.Status.State.Should().Be(SyncState.Synced);
        host.Service.Status.Pending.Should().Be(0);
        host.Service.Status.LastSyncAt.Should().NotBeNull();
    }

    [Fact]
    public async Task An_acknowledged_change_is_not_sent_again()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        await host.Service.SyncNowAsync();

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Request(0).Changes.Should().HaveCount(1);
        host.Request(1).Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_modified_entity_is_sent_again_with_the_version_the_server_knows()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1);
        await host.Service.SyncNowAsync();
        await host.PutAsync(id, T2, "Karim");

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        var change = host.Request(1).Changes.Should().ContainSingle().Subject;
        change.UpdatedAt.Should().Be(T2);
        change.KnownUpdatedAt.Should().Be(T1);
    }

    [Fact]
    public async Task A_new_entity_is_sent_without_a_known_version()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Request().Changes.Should().ContainSingle().Which.KnownUpdatedAt.Should().BeNull();
    }

    [Fact]
    public async Task Offline_the_changes_stay_pending_and_leave_when_the_network_is_back()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        host.Handler.Fail();

        // Act
        await host.Service.SyncNowAsync();
        var offline = host.Service.Status;
        host.RespondApplied();
        await host.Service.SyncNowAsync();

        // Assert
        offline.State.Should().Be(SyncState.Offline);
        offline.Pending.Should().Be(1);
        host.Service.Status.State.Should().Be(SyncState.Synced);
        host.Request().Changes.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_replayed_request_answered_as_duplicate_creates_nothing_new_and_is_acknowledged()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        host.Respond(request => Reply(results: request.Changes
            .Select(change => new SyncResult(change.Store, change.Id, SyncOutcome.Duplicate, null))
            .ToList()));

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Synced);
        host.Service.Status.Conflicts.Should().Be(0);
    }

    [Fact]
    public async Task The_server_version_replaces_ours_when_it_is_the_one_kept_and_the_conflict_is_journaled()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1, "Ali");
        host.Respond(request => Reply(
            results: [new SyncResult(SyncStores.Players, id, SyncOutcome.Superseded, Record(id, T2, "Karim", 5))],
            changes: [Record(id, T2, "Karim", 5)],
            cursor: 5));

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        NameOf(await host.ReadAsync(id)).Should().Be("Karim");
        host.Service.Status.Conflicts.Should().Be(1);
        host.Service.Status.HasRemoteChanges.Should().BeTrue();
        host.Service.Status.State.Should().Be(SyncState.Synced);
    }

    [Fact]
    public async Task An_edit_made_during_the_exchange_is_not_overwritten_and_is_sent_next_time()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1, "Ali");
        host.Respond(request =>
        {
            host.PutAsync(id, T3, "Sami").GetAwaiter().GetResult();
            var kept = Record(id, T2, "Karim", 5);
            return Reply(results: [new SyncResult(SyncStores.Players, id, SyncOutcome.Superseded, kept)]);
        });

        // Act
        await host.Service.SyncNowAsync();
        var afterFirst = host.Service.Status;
        host.RespondApplied();
        await host.Service.SyncNowAsync();

        // Assert
        NameOf(await host.ReadAsync(id)).Should().Be("Sami");
        afterFirst.State.Should().Be(SyncState.Pending);
        var second = host.Request().Changes.Should().ContainSingle().Subject;
        second.UpdatedAt.Should().Be(T3);
        second.KnownUpdatedAt.Should().Be(T2, "l'appareil sait maintenant ce que le serveur garde");
    }

    [Fact]
    public async Task A_record_from_another_device_is_stored_and_the_cursor_is_kept()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        host.Respond(request => Reply(changes: [Record(id, T1, "Ali", 7)], cursor: 7));

        // Act
        await host.Service.SyncNowAsync();
        await host.Service.SyncNowAsync();

        // Assert
        NameOf(await host.ReadAsync(id)).Should().Be("Ali");
        host.Service.Status.HasRemoteChanges.Should().BeTrue();
        host.Request(1).Cursor.Should().Be(7);
        host.Service.Status.Pending.Should().Be(0, "ce qui vient du serveur n'est pas à renvoyer");
    }

    [Fact]
    public async Task A_logical_deletion_from_another_device_reaches_this_one()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1);
        await host.Service.SyncNowAsync();
        host.Respond(request => Reply(changes: [Record(id, T2, "Ali", 9, deletedAt: T2)], cursor: 9));

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        var local = await host.ReadAsync(id);
        local.GetProperty("deletedAt").GetDateTimeOffset().Should().Be(T2);
        host.Service.Status.Pending.Should().Be(0);
    }

    [Fact]
    public async Task A_logical_deletion_made_here_is_sent()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1);
        await host.Service.SyncNowAsync();
        await host.PutAsync(id, T2, deletedAt: T2);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Request().Changes.Should().ContainSingle().Which.DeletedAt.Should().Be(T2);
    }

    [Fact]
    public async Task A_newer_local_edit_wins_over_an_older_remote_record()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1);
        await host.Service.SyncNowAsync();
        await host.PutAsync(id, T3, "Local");
        host.Respond(request => Reply(changes: [Record(id, T2, "Remote", 4)], cursor: 4));

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        NameOf(await host.ReadAsync(id)).Should().Be("Local");
        host.Service.Status.Conflicts.Should().Be(0);
        host.Service.Status.Pending.Should().Be(1, "la modification locale reste à envoyer");
    }

    [Fact]
    public async Task An_older_local_edit_loses_to_a_newer_remote_record_and_is_journaled()
    {
        // Arrange
        using var host = new SyncHarness();
        var id = Guid.NewGuid();
        await host.PutAsync(id, T1);
        await host.Service.SyncNowAsync();
        await host.PutAsync(id, T2, "Local");
        host.Respond(request => Reply(changes: [Record(id, T3, "Remote", 4)], cursor: 4));

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        NameOf(await host.ReadAsync(id)).Should().Be("Remote");
        host.Service.Status.Conflicts.Should().Be(1);
        host.Service.Status.Pending.Should().Be(0);
    }

    [Fact]
    public async Task A_reset_cursor_makes_everything_to_be_sent_again()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        await host.Service.SyncNowAsync();
        host.Respond(request => Reply(reset: true));

        // Act
        await host.Service.SyncNowAsync();
        var afterReset = host.Service.Status;
        host.RespondApplied();
        await host.Service.SyncNowAsync();

        // Assert
        afterReset.Pending.Should().Be(1);
        host.Request().Changes.Should().HaveCount(1);
    }

    [Fact]
    public async Task More_pages_are_asked_for_right_away()
    {
        // Arrange
        using var host = new SyncHarness();
        host.Respond(request => request.Cursor == 0
            ? Reply(changes: [Record(Guid.NewGuid(), T1, version: 1)], cursor: 1, hasMore: true)
            : Reply(changes: [Record(Guid.NewGuid(), T2, version: 2)], cursor: 2));

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Handler.Requests.Should().HaveCount(2);
        host.Request(1).Cursor.Should().Be(1);
    }

    [Fact]
    public async Task More_than_a_batch_of_changes_is_sent_in_several_requests()
    {
        // Arrange
        using var host = new SyncHarness();
        for (var i = 0; i < SyncService.BatchSize + 5; i++)
        {
            await host.PutAsync(Guid.NewGuid(), T1.AddSeconds(i));
        }

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Request(0).Changes.Should().HaveCount(SyncService.BatchSize);
        host.Request(1).Changes.Should().HaveCount(5);
        host.Service.Status.Pending.Should().Be(0);
    }

    [Fact]
    public async Task The_device_keeps_the_same_identifier()
    {
        // Arrange
        using var host = new SyncHarness();

        // Act
        await host.Service.SyncNowAsync();
        await host.Service.SyncNowAsync();

        // Assert
        host.Request(0).DeviceId.Should().NotBeNullOrEmpty().And.Be(host.Request(1).DeviceId);
    }

    [Fact]
    public async Task Data_that_belongs_to_another_account_is_never_sent()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        await host.State.SaveAsync(new SyncSnapshot { UserId = "someone-else" });

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Error);
        host.Service.Status.Problem.Should().Be(SyncProblem.OtherAccount);
        host.Handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task The_first_synchronization_of_an_empty_device_attaches_it_to_the_account()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        (await host.State.LoadAsync()).UserId.Should().Be("user-1");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, SyncProblem.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, SyncProblem.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest, SyncProblem.Rejected)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, SyncProblem.Rejected)]
    [InlineData(HttpStatusCode.InternalServerError, SyncProblem.Server)]
    [InlineData(HttpStatusCode.ServiceUnavailable, SyncProblem.Server)]
    public async Task A_refusal_from_the_server_is_an_error_and_keeps_the_changes(
        HttpStatusCode status, SyncProblem expected)
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        host.Handler.Respond = _ => new HttpResponseMessage(status);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Error);
        host.Service.Status.Problem.Should().Be(expected);
        host.Service.Status.Pending.Should().Be(1);
    }

    [Fact]
    public async Task An_unreadable_answer_is_a_server_error()
    {
        // Arrange
        using var host = new SyncHarness();
        host.Handler.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, "not json");

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.Problem.Should().Be(SyncProblem.Server);
    }

    [Fact]
    public async Task An_error_can_be_retried()
    {
        // Arrange
        using var host = new SyncHarness();
        await host.PutAsync(Guid.NewGuid(), T1);
        host.Handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        await host.Service.SyncNowAsync();

        // Act
        host.RespondApplied();
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Synced);
        host.Service.Status.Problem.Should().Be(SyncProblem.None);
    }

    [Fact]
    public async Task Nothing_happens_without_a_signed_in_account()
    {
        // Arrange
        using var host = new SyncHarness();
        host.Account.Session = null;
        await host.PutAsync(Guid.NewGuid(), T1);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Disabled);
        host.Handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("alfariq-api.onrender.com")]
    public async Task Nothing_happens_without_a_valid_api_address(string? address)
    {
        // Arrange
        using var host = new SyncHarness(address);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Disabled);
        host.Handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task An_expired_token_that_cannot_be_renewed_waits_for_the_network()
    {
        // Arrange
        using var host = new SyncHarness();
        host.Account.Token = null;
        await host.PutAsync(Guid.NewGuid(), T1);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Service.Status.State.Should().Be(SyncState.Offline);
        host.Service.Status.Pending.Should().Be(1);
        host.Handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Changes_in_every_synchronized_store_are_sent()
    {
        // Arrange
        using var host = new SyncHarness();
        foreach (var store in SyncStores.All)
        {
            var id = Guid.NewGuid();
            await host.Store.PutAsync(store, id.ToString("D"), Payload(id, T1).GetRawText());
        }

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Request().Changes.Select(change => change.Store).Should().BeEquivalentTo(SyncStores.All);
    }

    [Fact]
    public async Task Acknowledging_the_remote_changes_clears_the_flag()
    {
        // Arrange
        using var host = new SyncHarness();
        host.Respond(request => Reply(changes: [Record(Guid.NewGuid(), T1)], cursor: 1));
        await host.Service.SyncNowAsync();

        // Act
        host.Service.AcknowledgeRemoteChanges();

        // Assert
        host.Service.Status.HasRemoteChanges.Should().BeFalse();
    }

    private static string NameOf(System.Text.Json.JsonElement payload) =>
        payload.GetProperty("name").GetString()!;
}
