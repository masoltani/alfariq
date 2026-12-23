using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AlFariq.Infrastructure;

public static class DatabaseServiceCollectionExtensions
{
    /// <summary>Les options de connexion, communes à l'API, au migrateur et à l'outil <c>dotnet ef</c>.</summary>
    public static DbContextOptionsBuilder UseAlFariqDatabase(
        this DbContextOptionsBuilder builder, string urlOrConnectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseNpgsql(
            PostgresConnectionString.Resolve(urlOrConnectionString),
            npgsql => npgsql.MigrationsHistoryTable(
                AlFariqDbContext.MigrationsHistoryTable, AlFariqDbContext.SchemaName));
        return builder;
    }

    /// <summary>Version typée : <c>.Options</c> reste un <c>DbContextOptions&lt;T&gt;</c>.</summary>
    public static DbContextOptionsBuilder<TContext> UseAlFariqDatabase<TContext>(
        this DbContextOptionsBuilder<TContext> builder, string urlOrConnectionString)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);

        ((DbContextOptionsBuilder)builder).UseAlFariqDatabase(urlOrConnectionString);
        return builder;
    }

    /// <summary>
    /// Enregistre la base. Sans adresse, rien n'est enregistré : l'API démarre quand même et son point
    /// <c>/health/ready</c> indique que la base n'est pas configurée.
    /// </summary>
    public static IServiceCollection AddAlFariqDatabase(this IServiceCollection services, string? urlOrConnectionString)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!string.IsNullOrWhiteSpace(urlOrConnectionString))
        {
            services.AddDbContext<AlFariqDbContext>(options => options.UseAlFariqDatabase(urlOrConnectionString));
            services.AddScoped<ISyncStore, PostgresSyncStore>();
            services.AddScoped<IInvitationStore, PostgresInvitationStore>();
            services.AddScoped<INotificationStore, PostgresNotificationStore>();
            services.AddScoped<IAccountStore, PostgresAccountStore>();
        }

        return services;
    }
}
