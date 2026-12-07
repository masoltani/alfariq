using AlFariq.Infrastructure;

namespace AlFariq.Api;

/// <summary>La commande <c>--migrate</c>, lancée par la CI avant chaque déploiement.</summary>
public static class MigrationCommand
{
    /// <returns>0 si la base est à jour ; 1 si l'adresse manque ou si une migration échoue.</returns>
    public static async Task<int> RunAsync(string? databaseUrl, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (string.IsNullOrWhiteSpace(databaseUrl))
        {
            await output.WriteLineAsync("Aucune adresse de base : définir MIGRATION_DATABASE_URL ou DATABASE_URL.");
            return 1;
        }

        try
        {
            var applied = await DatabaseMigrator.MigrateAsync(databaseUrl);
            await output.WriteLineAsync(applied.Count == 0
                ? "Base déjà à jour."
                : $"{applied.Count} migration(s) appliquée(s) : {string.Join(", ", applied)}.");
            return 0;
        }
        catch (Exception exception)
        {
            // Le message d'une exception de connexion peut contenir l'hôte ; il reste dans les journaux de la CI.
            await output.WriteLineAsync($"Échec de la migration : {exception.GetType().Name}.");
            await Console.Error.WriteLineAsync(exception.ToString());
            return 1;
        }
    }
}
