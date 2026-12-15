using AlFariq.Application.Auth;
using AwesomeAssertions;

namespace AlFariq.Client.Core.Tests;

public class AuthInputTests
{
    [Theory]
    [InlineData("  Ali@Example.COM ", "ali@example.com")]
    [InlineData(null, "")]
    public void NormalizeEmail_trims_and_lowercases(string? input, string expected)
    {
        // Arrange
        // Act
        var result = AuthInput.NormalizeEmail(input);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("ali@example.com", true)]
    [InlineData(" ali@example.com ", true)]
    [InlineData("ali.b+sport@mail.example.fr", true)]
    [InlineData("ali@example", false)]
    [InlineData("ali example@mail.com", false)]
    [InlineData("@example.com", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidEmail_accepts_only_plausible_addresses(string? email, bool expected)
    {
        // Arrange
        // Act
        var result = AuthInput.IsValidEmail(email);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("12345678", true)]
    [InlineData("1234567", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidPassword_requires_eight_characters(string? password, bool expected)
    {
        // Arrange
        // Act
        var result = AuthInput.IsValidPassword(password);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("123456", true, "123456")]
    [InlineData(" 123 456 ", true, "123456")]
    [InlineData("1234567890", true, "1234567890")]
    [InlineData("12345", false, "12345")]
    [InlineData("12345678901", false, "12345678901")]
    [InlineData("12a456", false, "12a456")]
    [InlineData("", false, "")]
    [InlineData(null, false, "")]
    public void TryNormalizeCode_accepts_six_to_ten_digits_and_ignores_spaces(
        string? input, bool expectedValid, string expectedCode)
    {
        // Arrange
        // Act
        var valid = AuthInput.TryNormalizeCode(input, out var code);

        // Assert
        valid.Should().Be(expectedValid);
        code.Should().Be(expectedCode);
    }
}
