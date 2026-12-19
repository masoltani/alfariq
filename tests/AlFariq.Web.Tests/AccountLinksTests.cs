using AwesomeAssertions;
using AlFariq.UI.Services;

namespace AlFariq.Web.Tests;

public class AccountLinksTests
{
    [Theory]
    [InlineData("invitation/0123456789012345678901234567890123456789012", true)]
    [InlineData("invitation/abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMN-_0", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("invitation/trop-court", false)]
    [InlineData("https://example.test/invitation/0123456789012345678901234567890123456789012", false)]
    [InlineData("//example.test/x", false)]
    [InlineData("equipes", false)]
    [InlineData("invitation/0123456789012345678901234567890123456789012/../compte", false)]
    [InlineData("invitation/0123456789012345678901234567890123456789012\n", false)]
    public void Only_an_invitation_address_is_accepted_as_a_return_path(string? path, bool expected)
    {
        // Arrange
        // Act
        var accepted = AccountLinks.IsInvitationPath(path);

        // Assert
        accepted.Should().Be(expected);
    }
}
