using System.Net;
using System.Text.Json;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Storage;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-031 : le centre de notifications, avec une copie gardée pour le hors ligne et un badge.</summary>
public sealed class NotificationFeedTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly Fixture _fixture = new();
    private readonly StubHttpHandler _server = new();
    private readonly FakeAccount _account = new();
    private readonly InMemoryDocumentStore _store = new();

    private NotificationFeed Feed() => new(
        new InvitationClient(new HttpClient(_server), new SyncOptions { ApiUrl = "https://api.example.test" }, _account),
        _store,
        _account);

    private AppNotification Notification(NotificationType type = NotificationType.Promoted, bool read = false) => new(
        _fixture.Create<Guid>(), type, InvitationTarget.Match, _fixture.Create<Guid>(), _fixture.Create<Guid>(),
        "Match du jeudi", "Sami", null, Now, read);

    private void ServerReturns(params AppNotification[] items) =>
        _server.Respond = _ => StubHttpHandler.Json(
            HttpStatusCode.OK,
            JsonSerializer.Serialize(new NotificationList(items, items.Count(item => !item.IsRead)), Web));

    [Fact]
    public async Task The_notifications_are_read_from_the_server_and_the_badge_counts_the_unread()
    {
        // Arrange
        ServerReturns(Notification(), Notification(read: true));
        var feed = Feed();

        // Act
        var result = await feed.RefreshAsync();

        // Assert
        result.Succeeded.Should().BeTrue();
        result.FromCache.Should().BeFalse();
        result.Value!.Items.Should().HaveCount(2);
        feed.Unread.Should().Be(1);
        var sent = _server.Requests.Should().ContainSingle().Subject;
        sent.Uri.AbsoluteUri.Should().Be("https://api.example.test/notifications");
        sent.Bearer.Should().Be("token");
    }

    [Fact]
    public async Task Without_network_the_last_notifications_received_are_shown_and_marked_as_such()
    {
        // Arrange
        ServerReturns(Notification(NotificationType.MatchCancelled));
        await Feed().RefreshAsync();
        _server.Fail();

        // Act
        var result = await Feed().RefreshAsync();

        // Assert
        result.Succeeded.Should().BeTrue();
        result.FromCache.Should().BeTrue();
        result.Value!.Items.Single().Type.Should().Be(NotificationType.MatchCancelled);
    }

    [Fact]
    public async Task Without_network_and_without_a_copy_the_problem_is_reported()
    {
        // Arrange
        _server.Fail();

        // Act
        var result = await Feed().RefreshAsync();

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.Offline);
    }

    [Fact]
    public async Task New_notifications_appear_at_the_next_reading_after_the_network_returns()
    {
        // Arrange
        var first = Notification();
        ServerReturns(first);
        await Feed().RefreshAsync();
        _server.Fail();
        await Feed().RefreshAsync();
        var second = Notification(NotificationType.MatchChanged);
        ServerReturns(second, first);

        // Act
        var result = await Feed().RefreshAsync();

        // Assert
        result.FromCache.Should().BeFalse();
        result.Value!.Items.Select(item => item.Id).Should().Equal(second.Id, first.Id);
    }

    [Fact]
    public async Task The_badge_is_refreshed_without_loading_the_list_and_keeps_its_value_offline()
    {
        // Arrange
        _server.Respond = _ => StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new UnreadCount(3), Web));
        var feed = Feed();
        var changes = 0;
        feed.Changed += () => changes++;

        // Act
        await feed.RefreshUnreadAsync();
        var online = feed.Unread;
        _server.Fail();
        await feed.RefreshUnreadAsync();

        // Assert
        online.Should().Be(3);
        feed.Unread.Should().Be(3);
        changes.Should().Be(1);
        _server.Requests.First().Uri.AbsoluteUri.Should().Be("https://api.example.test/notifications/unread");
    }

    [Fact]
    public async Task Marking_as_read_updates_the_list_the_badge_and_the_copy()
    {
        // Arrange
        var item = Notification();
        ServerReturns(item);
        var feed = Feed();
        await feed.RefreshAsync();
        ServerReturns(item with { IsRead = true });

        // Act
        var result = await feed.MarkReadAsync([item.Id]);
        var markRequest = _server.Requests.Last();
        _server.Fail();
        var offline = await Feed().RefreshAsync();

        // Assert
        result.Succeeded.Should().BeTrue();
        feed.Unread.Should().Be(0);
        offline.Value!.Items.Single().IsRead.Should().BeTrue();
        markRequest.Method.Should().Be(HttpMethod.Post);
    }

    [Fact]
    public async Task Marking_as_read_needs_the_network()
    {
        // Arrange
        var item = Notification();
        ServerReturns(item);
        var feed = Feed();
        await feed.RefreshAsync();
        _server.Fail();

        // Act
        var result = await feed.MarkReadAsync(null);

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Problem.Should().Be(InvitationProblem.Offline);
        feed.Unread.Should().Be(1);
    }

    [Fact]
    public async Task Another_account_on_the_same_device_sees_neither_the_copy_nor_the_badge()
    {
        // Arrange
        ServerReturns(Notification());
        var feed = Feed();
        await feed.RefreshAsync();
        _account.Session = _account.Session! with { UserId = "user-2" };
        _server.Fail();

        // Act
        var result = await Feed().RefreshAsync();

        // Assert
        result.Succeeded.Should().BeFalse();
        feed.Unread.Should().Be(0);
    }
}
