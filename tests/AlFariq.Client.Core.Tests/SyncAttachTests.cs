using AlFariq.Application;
using AlFariq.Application.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using static AlFariq.Client.Core.Tests.SyncHarness;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-023 : rattacher au compte les données créées avant la connexion.</summary>
public sealed class SyncAttachTests
{
    private readonly Fixture _fixture = new();

    private sealed class CountingMerger : IProfileMerger
    {
        public int Calls { get; private set; }

        public Task<bool> MergeAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(false);
        }
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Profiles_are_merged_only_after_a_complete_exchange(bool offline, int expectedCalls)
    {
        // Arrange
        var merger = new CountingMerger();
        using var host = new SyncHarness(profiles: merger);
        if (offline)
        {
            host.Handler.Fail();
        }

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        merger.Calls.Should().Be(expectedCalls);
    }

    [Fact]
    public async Task With_local_data_nothing_is_exchanged_before_the_user_agrees()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        await host.PutAsync(_fixture.Create<Guid>(), T1);
        await host.PutAsync(_fixture.Create<Guid>(), T1, deletedAt: T2);

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        host.Handler.Requests.Should().BeEmpty();
        host.Service.Status.State.Should().Be(SyncState.AwaitingAttach);
        host.Service.Status.Offer.Should().Be(new AttachOffer("user-1", Players: 1, Matches: 0, Postponed: false));
    }

    [Fact]
    public async Task A_device_without_data_is_attached_without_asking_even_offline()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        host.Handler.Fail();

        // Act
        await host.Service.SyncNowAsync();

        // Assert
        (await host.State.LoadAsync()).UserId.Should().Be("user-1");
        host.Service.Status.Offer.Should().BeNull();
    }

    [Fact]
    public async Task Agreeing_sends_the_local_data_with_the_same_identifiers()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        var id = _fixture.Create<Guid>();
        await host.PutAsync(id, T1);
        await host.Service.SyncNowAsync();

        // Act
        await host.Service.AttachLocalDataAsync();

        // Assert
        host.Request().Changes.Should().ContainSingle().Which.Id.Should().Be(id);
        host.Service.Status.State.Should().Be(SyncState.Synced);
        host.Service.Status.Offer.Should().BeNull();
    }

    [Fact]
    public async Task Agreeing_again_sends_nothing_twice()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        await host.PutAsync(_fixture.Create<Guid>(), T1);
        await host.Service.SyncNowAsync();
        await host.Service.AttachLocalDataAsync();

        // Act
        await host.Service.AttachLocalDataAsync();
        await host.Service.SyncNowAsync();

        // Assert
        host.Handler.Requests.SelectMany((_, index) => host.Request(index).Changes).Should().ContainSingle();
    }

    [Fact]
    public async Task A_failure_after_the_first_batch_keeps_the_local_data_and_resumes_with_the_rest()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        var ids = _fixture.CreateMany<Guid>(AlFariq.Client.Core.Sync.SyncService.BatchSize + 1).ToList();
        foreach (var id in ids)
        {
            await host.PutAsync(id, T1);
        }

        await host.Service.SyncNowAsync();
        host.Respond(request =>
        {
            // La connexion tombe après la réponse au premier lot.
            host.Handler.Fail();
            return Reply(results: request.Changes
                .Select(change => new SyncResult(change.Store, change.Id, SyncOutcome.Applied, null))
                .ToList());
        });

        // Act
        await host.Service.AttachLocalDataAsync();
        var interrupted = host.Service.Status;
        host.RespondApplied();
        await host.Service.SyncNowAsync();

        // Assert
        interrupted.State.Should().Be(SyncState.Offline);
        interrupted.Pending.Should().Be(1);
        (await host.Store.GetAllAsync(SyncStores.Players)).Should().HaveCount(ids.Count);
        host.Request().Changes.Should().ContainSingle();
        host.Service.Status.State.Should().Be(SyncState.Synced);
    }

    [Fact]
    public async Task Later_is_remembered_and_still_sends_nothing()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        await host.PutAsync(_fixture.Create<Guid>(), T1);
        await host.Service.SyncNowAsync();

        // Act
        await host.Service.PostponeAttachAsync();
        await host.Service.SyncNowAsync();

        // Assert
        host.Handler.Requests.Should().BeEmpty();
        host.Service.Status.Offer!.Postponed.Should().BeTrue();
    }

    [Fact]
    public async Task An_offer_shown_to_one_account_does_not_attach_the_data_to_another()
    {
        // Arrange
        using var host = new SyncHarness(attached: false);
        await host.PutAsync(_fixture.Create<Guid>(), T1);
        await host.Service.SyncNowAsync();
        host.Account.Session = host.Account.Session! with { UserId = _fixture.Create<string>() };

        // Act
        await host.Service.AttachLocalDataAsync();

        // Assert
        host.Handler.Requests.Should().BeEmpty();
        (await host.State.LoadAsync()).UserId.Should().BeNull();
    }
}
