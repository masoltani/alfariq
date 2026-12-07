using AlFariq.Infrastructure;
using Npgsql;

namespace AlFariq.Api.Tests;

public class PostgresConnectionStringTests
{
    [Fact]
    public void Resolve_converts_a_supabase_url_to_npgsql_pairs_with_tls_required()
    {
        // Arrange
        const string url = "postgresql://postgres.abc:p%40ss%2Fw0rd@aws-0-eu.pooler.supabase.com:6543/postgres";

        // Act
        var result = new NpgsqlConnectionStringBuilder(PostgresConnectionString.Resolve(url));

        // Assert
        result.Host.Should().Be("aws-0-eu.pooler.supabase.com");
        result.Port.Should().Be(6543);
        result.Database.Should().Be("postgres");
        result.Username.Should().Be("postgres.abc");
        result.Password.Should().Be("p@ss/w0rd");
        result.SslMode.Should().Be(SslMode.Require);
    }

    [Fact]
    public void Resolve_uses_the_default_port_when_the_url_has_none()
    {
        // Arrange
        const string url = "postgres://user:pwd@db.example.com/alfariq";

        // Act
        var result = new NpgsqlConnectionStringBuilder(PostgresConnectionString.Resolve(url));

        // Assert
        result.Port.Should().Be(5432);
    }

    [Fact]
    public void Resolve_does_not_force_tls_on_localhost()
    {
        // Arrange
        const string url = "postgres://postgres:pwd@localhost:5432/alfariq";

        // Act
        var result = new NpgsqlConnectionStringBuilder(PostgresConnectionString.Resolve(url));

        // Assert
        result.SslMode.Should().Be(SslMode.Prefer);
    }

    [Fact]
    public void Resolve_honours_the_sslmode_of_the_url()
    {
        // Arrange
        const string url = "postgres://user:pwd@db.example.com/alfariq?sslmode=VerifyFull";

        // Act
        var result = new NpgsqlConnectionStringBuilder(PostgresConnectionString.Resolve(url));

        // Assert
        result.SslMode.Should().Be(SslMode.VerifyFull);
    }

    [Fact]
    public void Resolve_returns_a_keyword_connection_string_unchanged()
    {
        // Arrange
        const string value = "Host=localhost;Database=alfariq;Username=postgres";

        // Act
        var result = PostgresConnectionString.Resolve(value);

        // Assert
        result.Should().Be(value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("postgres://user:pwd@db.example.com")]
    [InlineData("postgres://:pwd@db.example.com/alfariq")]
    [InlineData("postgres:///alfariq")]
    public void Resolve_rejects_an_empty_or_incomplete_value(string? value)
    {
        // Arrange
        // Act
        var act = () => PostgresConnectionString.Resolve(value);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Resolve_never_puts_the_password_in_the_error_message()
    {
        // Arrange
        const string url = "postgres://user:Sup3rSecret@db.example.com";

        // Act
        var act = () => PostgresConnectionString.Resolve(url);

        // Assert
        act.Should().Throw<ArgumentException>().Which.Message.Should().NotContain("Sup3rSecret");
    }
}
