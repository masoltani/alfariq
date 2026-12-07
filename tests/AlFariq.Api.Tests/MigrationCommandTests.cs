namespace AlFariq.Api.Tests;

public class MigrationCommandTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RunAsync_fails_with_a_message_when_no_database_address_is_given(string? url)
    {
        // Arrange
        var output = new StringWriter();

        // Act
        var code = await MigrationCommand.RunAsync(url, output);

        // Assert
        code.Should().Be(1);
        output.ToString().Should().Contain("MIGRATION_DATABASE_URL");
    }

    [Fact]
    public async Task RunAsync_fails_without_echoing_the_address_when_the_address_is_invalid()
    {
        // Arrange
        const string url = "postgres://user:Sup3rSecret@db.example.com";
        var output = new StringWriter();

        // Act
        var code = await MigrationCommand.RunAsync(url, output);

        // Assert
        code.Should().Be(1);
        output.ToString().Should().NotContain("Sup3rSecret");
    }
}
