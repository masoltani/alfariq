using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AlFariq.Application;

public static class DependencyInjection
{
    /// <summary>Enregistre les cas d'usage de l'application.</summary>
    /// <remarks>Les dépôts qu'ils utilisent sont enregistrés par l'hôte.</remarks>
    public static IServiceCollection AddAlFariqApplication(this IServiceCollection services)
    {
        services.TryAddSingleton<IUpcomingMatchQuery, UpcomingMatchQuery>();
        services.TryAddSingleton<MatchService>();
        services.TryAddSingleton<ProfileService>();
        services.TryAddSingleton<TeamService>();
        services.TryAddSingleton<IProfileMerger, ProfileMerger>();
        services.TryAddSingleton<PlayerService>();
        services.TryAddSingleton<SquadService>();
        services.TryAddSingleton<LineupService>();
        services.TryAddSingleton<ResultService>();
        services.TryAddSingleton<MatchClockService>();
        services.TryAddSingleton<MatchHistoryService>();
        services.TryAddSingleton<StatisticsService>();
        services.TryAddSingleton<BackupService>();
        services.TryAddSingleton<Auth.AccountDataService>();
        services.TryAddSingleton<Sharing.SharedChangeService>();
        return services;
    }
}
