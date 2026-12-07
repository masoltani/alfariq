using AlFariq.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AlFariq.Api;

/// <summary>
/// La base répond-elle, et ses migrations sont-elles toutes appliquées ? Le détail renvoyé ne contient jamais le
/// message d'une exception, qui pourrait révéler l'adresse de la base ; il est dans les journaux.
/// </summary>
public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly IServiceProvider _services;
    private readonly ILogger<DatabaseHealthCheck> _logger;

    public DatabaseHealthCheck(IServiceProvider services, ILogger<DatabaseHealthCheck> logger)
    {
        _services = services;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var database = _services.GetService<AlFariqDbContext>();
        if (database is null)
        {
            return HealthCheckResult.Unhealthy("Base non configurée (DATABASE_URL absente).");
        }

        try
        {
            if (!await database.Database.CanConnectAsync(cancellationToken))
            {
                return HealthCheckResult.Unhealthy("Base injoignable.");
            }

            var pending = (await database.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
            return pending == 0
                ? HealthCheckResult.Healthy("Base à jour.")
                : HealthCheckResult.Unhealthy($"{pending} migration(s) en attente.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "La vérification de la base a échoué.");
            return HealthCheckResult.Unhealthy("Base en erreur.");
        }
    }
}
