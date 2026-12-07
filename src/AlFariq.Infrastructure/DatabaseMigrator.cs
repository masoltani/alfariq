using Microsoft.EntityFrameworkCore;

namespace AlFariq.Infrastructure;

/// <summary>
/// Applique les migrations en attente. Lancé par la CI, jamais à la main en production et jamais au démarrage de
/// l'API : ainsi l'API n'a pas besoin du droit de modifier le schéma.
/// </summary>
public static class DatabaseMigrator
{
    /// <summary>Applique les migrations et rend celles qui viennent d'être appliquées, dans l'ordre.</summary>
    public static async Task<IReadOnlyList<string>> MigrateAsync(
        string urlOrConnectionString, CancellationToken cancellationToken = default)
    {
        var options = new DbContextOptionsBuilder<AlFariqDbContext>()
            .UseAlFariqDatabase(urlOrConnectionString)
            .Options;

        await using var context = new AlFariqDbContext(options);
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        await context.Database.MigrateAsync(cancellationToken);
        return pending;
    }
}
