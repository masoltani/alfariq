using System.Net;
using System.Text.Json;
using AlFariq.Application.Invitations;
using AlFariq.Application.Sharing;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Sharing;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-070 (lot 4) : les modifications faites sans réseau partent au retour du réseau, dans l'ordre.</summary>
public sealed class SharedEditQueueTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Evening = new(2026, 12, 30, 20, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly StubHttpHandler _server = new();
    private readonly FakeAccount _account = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly Guid _teamId = Guid.NewGuid();

    private SharedEditQueue Queue()
    {
        var client = new InvitationClient(
            new HttpClient(_server), new SyncOptions { ApiUrl = "https://api.example.test" }, _account);
        return new SharedEditQueue(client, _store, _account, new FakeClock());
    }

    private QueuedEdit Edit(QueuedEditKind kind, Guid? item = null, string? name = "Karim", int version = 1) => new()
    {
        IsOwner = true,
        TargetId = _teamId,
        Kind = kind,
        ItemId = item,
        Name = name,
        StartsAt = Evening,
        PlayersPerSide = 5,
        ExpectedVersion = version,
    };

    private static HttpResponseMessage Ok() => new(HttpStatusCode.NoContent);

    private static HttpResponseMessage Conflict() => StubHttpHandler.Json(
        HttpStatusCode.Conflict,
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["status"] = 409, ["code"] = "conflict" }));

    private static HttpResponseMessage Created(Guid id) => StubHttpHandler.Json(
        HttpStatusCode.Created,
        JsonSerializer.Serialize(new RosterMember(id, "Karim", TeamRole.Player, null, 1, null, Evening), Web));

    private static HttpResponseMessage Slot(Guid id) => StubHttpHandler.Json(
        HttpStatusCode.OK, JsonSerializer.Serialize(new TeamFixture(id, Evening, null, 5, 2, null, Evening), Web));

    [Fact]
    public async Task Two_edits_of_the_same_player_become_one_with_the_oldest_version()
    {
        // Arrange
        var queue = Queue();
        var player = _fixture.Create<Guid>();
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterUpdate, player, "Karim B.", version: 3));

        // Act
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterRemove, player, null, version: 4));
        var pending = await queue.ListAsync(RosterTarget.OfTeam(_teamId));

        // Assert
        var only = pending.Should().ContainSingle().Subject;
        only.Kind.Should().Be(QueuedEditKind.RosterRemove);
        only.ExpectedVersion.Should().Be(3);
    }

    [Fact]
    public async Task Flushing_sends_the_edits_in_order_and_empties_the_queue()
    {
        // Arrange
        var queue = Queue();
        var player = _fixture.Create<Guid>();
        var match = _fixture.Create<Guid>();
        _server.Respond = request => request.Method == HttpMethod.Post ? Created(player)
            : request.Method == HttpMethod.Put ? Slot(match)
            : Ok();
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd));
        await queue.EnqueueAsync(Edit(QueuedEditKind.FixtureUpdate, match));
        await queue.EnqueueAsync(Edit(QueuedEditKind.FixtureRemove, _fixture.Create<Guid>()));

        // Act
        var sent = await queue.FlushAsync();

        // Assert
        sent.Should().Be(3);
        _server.Requests.Select(request => request.Method).Should().Equal(HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete);
        (await queue.ListAsync(RosterTarget.OfTeam(_teamId))).Should().BeEmpty();
    }

    [Fact]
    public async Task Flushing_stops_at_the_first_network_failure_and_keeps_everything()
    {
        // Arrange
        var queue = Queue();
        _server.Fail();
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd));
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd, name: "Nabil"));

        // Act
        var sent = await queue.FlushAsync();

        // Assert
        sent.Should().Be(0);
        _server.Requests.Should().ContainSingle();
        var pending = await queue.ListAsync(RosterTarget.OfTeam(_teamId));
        pending.Should().HaveCount(2);
        pending.Should().OnlyContain(edit => edit.Refused == null);
    }

    [Fact]
    public async Task A_conflict_marks_the_edit_as_refused_and_the_next_ones_still_go()
    {
        // Arrange
        var queue = Queue();
        var player = _fixture.Create<Guid>();
        _server.Respond = request => request.Method == HttpMethod.Put ? Conflict() : Created(player);
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterUpdate, player, "Karim B."));
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd, name: "Nabil"));

        // Act
        var sent = await queue.FlushAsync();
        var again = await queue.FlushAsync();

        // Assert
        sent.Should().Be(1);
        again.Should().Be(0);
        var left = (await queue.ListAsync(RosterTarget.OfTeam(_teamId))).Should().ContainSingle().Subject;
        left.Refused.Should().Be(InvitationProblem.Conflict);
        _server.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_discarded_edit_is_gone()
    {
        // Arrange
        var queue = Queue();
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd));
        var edit = (await queue.ListAsync(RosterTarget.OfTeam(_teamId)))[0];

        // Act
        await queue.DiscardAsync(edit.Id);

        // Assert
        (await queue.ListAsync(RosterTarget.OfTeam(_teamId))).Should().BeEmpty();
    }

    [Fact]
    public async Task Edits_belong_to_the_account_that_made_them()
    {
        // Arrange
        var queue = Queue();
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd));

        // Act
        _account.Session = _account.Session! with { UserId = "user-2" };
        var other = await queue.ListAsync(RosterTarget.OfTeam(_teamId));
        var sent = await queue.FlushAsync();

        // Assert
        other.Should().BeEmpty();
        sent.Should().Be(0);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Edits_of_another_team_or_of_a_joined_team_are_not_listed()
    {
        // Arrange
        var queue = Queue();
        await queue.EnqueueAsync(Edit(QueuedEditKind.RosterAdd));

        // Act
        var otherTeam = await queue.ListAsync(RosterTarget.OfTeam(Guid.NewGuid()));
        var asMember = await queue.ListAsync(RosterTarget.OfMembership(_teamId));

        // Assert
        otherTeam.Should().BeEmpty();
        asMember.Should().BeEmpty();
    }
}
