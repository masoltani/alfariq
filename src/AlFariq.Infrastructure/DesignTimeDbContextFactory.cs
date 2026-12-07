using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AlFariq.Infrastructure;

/// <summary>
/// Utilisée par <c>dotnet ef migrations add</c> : créer une migration ne demande aucune connexion, mais EF a besoin
/// d'options valides. <c>DATABASE_URL</c> est lue si elle existe ; sinon une base locale fictive suffit.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AlFariqDbContext>
{
    private const string LocalPlaceholder = "Host=localhost;Database=alfariq;Username=postgres";

    public AlFariqDbContext CreateDbContext(string[] args)
    {
        var url = Environment.GetEnvironmentVariable("DATABASE_URL");
        var options = new DbContextOptionsBuilder<AlFariqDbContext>()
            .UseAlFariqDatabase(string.IsNullOrWhiteSpace(url) ? LocalPlaceholder : url)
            .Options;
        return new AlFariqDbContext(options);
    }
}
