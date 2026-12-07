using AlFariq.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AlFariq.Api.Tests;

public class MigrationsTests
{
    private static AlFariqDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AlFariqDbContext>()
            .UseAlFariqDatabase("Host=localhost;Database=alfariq;Username=postgres")
            .Options;
        return new AlFariqDbContext(options);
    }

    [Fact]
    public void The_model_has_no_change_missing_from_the_migrations()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var pending = context.Database.HasPendingModelChanges();

        // Assert
        pending.Should().BeFalse("toute modification du modèle exige « dotnet ef migrations add »");
    }

    [Fact]
    public void Migrations_are_versioned_and_ordered_and_start_with_Initial()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var migrations = context.Database.GetMigrations().ToList();

        // Assert
        migrations.Should().NotBeEmpty();
        migrations.Should().BeInAscendingOrder();
        migrations[0].Should().EndWith("_Initial");
    }

    [Fact]
    public void The_history_table_lives_in_the_alfariq_schema()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var schema = context.Model.GetDefaultSchema();

        // Assert
        schema.Should().Be(AlFariqDbContext.SchemaName);
    }
}
