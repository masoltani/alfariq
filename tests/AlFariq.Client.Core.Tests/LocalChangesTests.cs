using AlFariq.Client.Core.Storage;
using AlFariq.Domain;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public sealed class LocalChangesTests
{
    private readonly InMemoryDocumentStore _store = new();
    private readonly LocalChanges _changes = new();
    private readonly LocalRepository<Player> _players;
    private int _raised;

    public LocalChangesTests()
    {
        _players = new LocalRepository<Player>(_store, new FakeClock(), LocalSchema.PlayersStore, _changes);
        _changes.Changed += () => _raised++;
    }

    [Fact]
    public async Task Adding_an_entity_raises_the_change()
    {
        // Act
        await _players.AddAsync(new Player { Name = "Ali" });

        // Assert
        _raised.Should().Be(1);
    }

    [Fact]
    public async Task Updating_an_entity_raises_the_change()
    {
        // Arrange
        var player = await _players.AddAsync(new Player { Name = "Ali" });
        _raised = 0;

        // Act
        player.Name = "Karim";
        await _players.UpdateAsync(player);

        // Assert
        _raised.Should().Be(1);
    }

    [Fact]
    public async Task Deleting_an_entity_raises_the_change()
    {
        // Arrange
        var player = await _players.AddAsync(new Player { Name = "Ali" });
        _raised = 0;

        // Act
        await _players.DeleteAsync(player.Id);

        // Assert
        _raised.Should().Be(1);
    }

    [Fact]
    public async Task Deleting_something_that_does_not_exist_raises_nothing()
    {
        // Act
        await _players.DeleteAsync(Guid.NewGuid());

        // Assert
        _raised.Should().Be(0);
    }

    [Fact]
    public async Task Reading_raises_nothing()
    {
        // Arrange
        var player = await _players.AddAsync(new Player { Name = "Ali" });
        _raised = 0;

        // Act
        await _players.GetAsync(player.Id);
        await _players.ListAsync();

        // Assert
        _raised.Should().Be(0);
    }

    [Fact]
    public async Task Restoring_a_backup_raises_the_change()
    {
        // Arrange
        var backup = new LocalBackupStore(_store, _changes);

        // Act
        await backup.ReplaceDataAsync(DataSnapshot.Empty);

        // Assert
        _raised.Should().Be(1);
    }

    [Fact]
    public async Task A_repository_without_a_listener_still_works()
    {
        // Arrange
        var repository = new LocalRepository<Player>(_store, new FakeClock(), LocalSchema.PlayersStore);

        // Act
        var player = await repository.AddAsync(new Player { Name = "Ali" });

        // Assert
        player.Name.Should().Be("Ali");
    }
}
