using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Storage;
using AutoFixture;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-071 : le lien complet reste copiable depuis l'appareil qui l'a créé, et nulle part ailleurs.</summary>
public sealed class InvitationLinkVaultTests
{
    private readonly Fixture _fixture = new();
    private readonly FakeAccount _account = new();
    private readonly InMemoryDocumentStore _store = new();

    private InvitationLinkVault Vault() => new(_store, _account);

    [Fact]
    public async Task A_saved_link_is_given_back()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        var vault = Vault();

        // Act
        await vault.SaveAsync(id, "https://api.example.test/i/abc");
        var link = await vault.GetAsync(id);

        // Assert
        link.Should().Be("https://api.example.test/i/abc");
    }

    [Fact]
    public async Task An_unknown_invitation_has_no_link()
    {
        // Arrange
        var vault = Vault();

        // Act
        var link = await vault.GetAsync(_fixture.Create<Guid>());

        // Assert
        link.Should().BeNull();
    }

    [Fact]
    public async Task A_forgotten_link_is_gone()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        var vault = Vault();
        await vault.SaveAsync(id, "https://api.example.test/i/abc");

        // Act
        await vault.ForgetAsync(id);
        var link = await vault.GetAsync(id);

        // Assert
        link.Should().BeNull();
    }

    [Fact]
    public async Task Another_account_on_the_same_device_does_not_see_the_link()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        var vault = Vault();
        await vault.SaveAsync(id, "https://api.example.test/i/abc");
        _account.Session = _account.Session! with { UserId = "user-2" };

        // Act
        var link = await vault.GetAsync(id);

        // Assert
        link.Should().BeNull();
    }

    [Fact]
    public async Task Nothing_is_kept_when_nobody_is_signed_in()
    {
        // Arrange
        var id = _fixture.Create<Guid>();
        _account.Session = null;
        var vault = Vault();

        // Act
        await vault.SaveAsync(id, "https://api.example.test/i/abc");
        _account.Session = new("access", "refresh", DateTimeOffset.UtcNow.AddDays(1), "user-1", "a@b.fr");
        var link = await vault.GetAsync(id);

        // Assert
        link.Should().BeNull();
    }
}
