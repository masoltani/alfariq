using AlFariq.Application.Auth;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public class AuthLinkTests
{
    private const string Page = "https://masoltani.github.io/alfariq/compte/lien";

    [Fact]
    public void Parse_reads_the_session_put_in_the_fragment_after_a_confirmation()
    {
        // Arrange
        var uri = $"{Page}#access_token=abc.def&expires_in=3600&refresh_token=ref-1&token_type=bearer&type=signup";

        // Act
        var link = AuthLink.Parse(uri);

        // Assert
        link.Should().NotBeNull();
        link!.AccessToken.Should().Be("abc.def");
        link.RefreshToken.Should().Be("ref-1");
        link.ExpiresIn.Should().Be(3600);
        link.Type.Should().Be("signup");
        link.HasSession.Should().BeTrue();
        link.IsError.Should().BeFalse();
        link.IsRecovery.Should().BeFalse();
    }

    [Fact]
    public void Parse_recognizes_a_password_recovery_link()
    {
        // Arrange
        var uri = $"{Page}#access_token=abc&refresh_token=ref&expires_in=3600&type=recovery";

        // Act
        var link = AuthLink.Parse(uri);

        // Assert
        link!.IsRecovery.Should().BeTrue();
    }

    [Fact]
    public void Parse_reads_an_expired_link_error_and_decodes_the_description()
    {
        // Arrange
        var uri = $"{Page}#error=access_denied&error_code=otp_expired"
                  + "&error_description=Email+link+is+invalid+or+has+expired%21";

        // Act
        var link = AuthLink.Parse(uri);

        // Assert
        link!.IsError.Should().BeTrue();
        link.ErrorCode.Should().Be("otp_expired");
        link.ErrorDescription.Should().Be("Email link is invalid or has expired!");
        link.HasSession.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://masoltani.github.io/alfariq/compte/lien")]
    [InlineData("https://masoltani.github.io/alfariq/compte/lien#")]
    [InlineData("https://masoltani.github.io/alfariq/compte/lien#section-2")]
    [InlineData("https://masoltani.github.io/alfariq/compte/lien#type=signup")]
    public void Parse_returns_null_when_the_address_carries_no_link_data(string? uri)
    {
        // Arrange
        // Act
        var link = AuthLink.Parse(uri);

        // Assert
        link.Should().BeNull();
    }
}
