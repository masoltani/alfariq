using AlFariq.Application;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;

using AwesomeAssertions;

using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-028 : relier un joueur du répertoire au compte d'une personne entrée par invitation.</summary>
public sealed class PlayerAccountLinkTests : IDisposable
{
    private readonly ServiceProvider _app;
    private readonly PlayerService _players;

    public PlayerAccountLinkTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDocumentStore>(new InMemoryDocumentStore());
        services.AddSingleton<TimeProvider>(new FakeClock());
        services.AddAlFariqApplication();
        services.AddLocalRepository<Profile>(LocalSchema.ProfilesStore);
        services.AddLocalRepository<Player>(LocalSchema.PlayersStore);
        _app = services.BuildServiceProvider();
        _players = _app.GetRequiredService<PlayerService>();
    }

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Linking_keeps_the_same_player_and_so_its_history()
    {
        // Arrange
        var player = await _players.AddAsync(new PlayerInput("Sami"));
        var account = Guid.NewGuid();

        // Act
        var linked = await _players.LinkAccountAsync(player.Id, account);

        // Assert
        linked.Id.Should().Be(player.Id);
        linked.AccountId.Should().Be(account);
        (await _players.FindAsync(player.Id))!.AccountId.Should().Be(account);
    }

    [Fact]
    public async Task Linking_the_same_account_twice_changes_nothing()
    {
        // Arrange
        var player = await _players.AddAsync(new PlayerInput("Sami"));
        var account = Guid.NewGuid();
        await _players.LinkAccountAsync(player.Id, account);

        // Act
        var again = await _players.LinkAccountAsync(player.Id, account);

        // Assert
        again.AccountId.Should().Be(account);
    }

    [Fact]
    public async Task A_player_already_linked_to_another_account_is_refused()
    {
        // Arrange
        var player = await _players.AddAsync(new PlayerInput("Sami"));
        await _players.LinkAccountAsync(player.Id, Guid.NewGuid());

        // Act
        var link = () => _players.LinkAccountAsync(player.Id, Guid.NewGuid());

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(link);
    }

    [Fact]
    public async Task An_account_already_linked_to_another_player_is_refused()
    {
        // Arrange
        var first = await _players.AddAsync(new PlayerInput("Sami"));
        var second = await _players.AddAsync(new PlayerInput("Nour"));
        var account = Guid.NewGuid();
        await _players.LinkAccountAsync(first.Id, account);

        // Act
        var link = () => _players.LinkAccountAsync(second.Id, account);

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(link);
        (await _players.FindAsync(second.Id))!.AccountId.Should().BeNull();
    }

    [Fact]
    public async Task The_organizer_can_undo_a_link_and_the_player_stays()
    {
        // Arrange
        var player = await _players.AddAsync(new PlayerInput("Sami"));
        var account = Guid.NewGuid();
        await _players.LinkAccountAsync(player.Id, account);

        // Act
        await _players.UnlinkAccountAsync(player.Id);
        var relinked = await _players.LinkAccountAsync(player.Id, Guid.NewGuid());

        // Assert
        relinked.Id.Should().Be(player.Id);
        relinked.AccountId.Should().NotBe(account);
    }

    [Fact]
    public async Task An_empty_account_is_refused()
    {
        // Arrange
        var player = await _players.AddAsync(new PlayerInput("Sami"));

        // Act
        var link = () => _players.LinkAccountAsync(player.Id, Guid.Empty);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(link);
    }
}
