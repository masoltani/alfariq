using AlFariq.Application;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;
using AutoFixture;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Client.Core.Tests;

/// <summary>US-024 : présentation, autres sports et visibilité du profil.</summary>
public sealed class ProfileDetailsTests
{
    private readonly Fixture _fixture = new();
    private readonly ProfileService _profiles;

    public ProfileDetailsTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDocumentStore>(new InMemoryDocumentStore());
        services.AddSingleton<TimeProvider>(new FakeClock());
        services.AddAlFariqApplication();
        services.AddLocalRepository<Profile>(LocalSchema.ProfilesStore);
        services.AddLocalRepository<Player>(LocalSchema.PlayersStore);
        _profiles = services.BuildServiceProvider().GetRequiredService<ProfileService>();
    }

    [Fact]
    public async Task A_new_profile_is_private()
    {
        // Act
        var profile = await _profiles.SaveAsync(new ProfileInput("Sami"));

        // Assert
        profile.Visibility.Should().Be(ProfileVisibility.Private);
    }

    [Fact]
    public async Task Details_left_out_of_a_later_save_are_kept()
    {
        // Arrange
        var bio = _fixture.Create<string>();
        await _profiles.SaveAsync(new ProfileInput("Sami", Bio: bio, Visibility: ProfileVisibility.Teams));

        // Act
        var profile = await _profiles.SaveAsync(new ProfileInput("Karim"));

        // Assert
        profile.Bio.Should().Be(bio);
        profile.Visibility.Should().Be(ProfileVisibility.Teams);
    }
}
