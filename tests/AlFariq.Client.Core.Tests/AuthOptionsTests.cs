using AlFariq.Client.Core.Auth;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public class AuthOptionsTests
{
    [Theory]
    [InlineData("https://abc.supabase.co", "sb_publishable_x", true)]
    [InlineData("  https://abc.supabase.co/  ", "sb_publishable_x", true)]
    [InlineData("http://localhost:54321", "key", true)]
    [InlineData("", "key", false)]
    [InlineData(null, "key", false)]
    [InlineData("abc.supabase.co", "key", false)]
    [InlineData("ftp://abc.supabase.co", "key", false)]
    [InlineData("https://abc.supabase.co", "", false)]
    [InlineData("https://abc.supabase.co", null, false)]
    public void IsConfigured_needs_a_valid_http_address_and_a_key(string? url, string? key, bool expected)
    {
        // Arrange
        var options = new AuthOptions { SupabaseUrl = url, PublishableKey = key };

        // Act
        var configured = options.IsConfigured;

        // Assert
        configured.Should().Be(expected);
    }

    [Theory]
    [InlineData("https://abc.supabase.co", "https://abc.supabase.co/auth/v1/signup")]
    [InlineData("https://abc.supabase.co/", "https://abc.supabase.co/auth/v1/signup")]
    [InlineData("https://abc.supabase.co/rest/v1", "https://abc.supabase.co/auth/v1/signup")]
    public void Endpoint_is_built_from_the_project_address(string url, string expected)
    {
        // Arrange
        var options = new AuthOptions { SupabaseUrl = url, PublishableKey = "key" };

        // Act
        var endpoint = options.Endpoint("signup");

        // Assert
        endpoint.ToString().Should().Be(expected);
    }

    [Fact]
    public void Endpoint_fails_when_the_project_is_not_configured()
    {
        // Arrange
        var options = new AuthOptions();

        // Act
        var act = () => options.Endpoint("signup");

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }
}
