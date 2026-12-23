using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Application.Notifications;
using AlFariq.Application.Sharing;
using AlFariq.Application.Sync;
using AlFariq.Client.Core.Invitations;
using AlFariq.Client.Core.Sharing;
using AlFariq.Client.Core.Storage;
using AlFariq.Client.Core.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AlFariq.Client.Core;

public static class SyncDependencyInjection
{
    /// <summary>
    /// Enregistre la synchronisation (US-022). Sans adresse d'API, elle reste inactive et l'appli fonctionne comme
    /// avant ; elle exige aussi le compte (<c>AddAlFariqAccount</c>) et le stockage (<c>AddAlFariqClientCore</c>).
    /// </summary>
    public static IServiceCollection AddAlFariqSync(this IServiceCollection services, SyncOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LocalChanges>();
        services.TryAddSingleton(options);
        services.TryAddSingleton<SyncStateStore>();
        services.TryAddSingleton(sp => new SyncApiClient(
            // L'API gratuite s'endort : son réveil peut prendre une minute.
            new HttpClient { Timeout = TimeSpan.FromSeconds(90) },
            sp.GetRequiredService<SyncOptions>()));
        services.TryAddSingleton<SyncService>();
        services.TryAddSingleton<ISyncService>(sp => sp.GetRequiredService<SyncService>());

        // US-026 : les invitations par lien passent par la même API.
        services.TryAddSingleton<IInvitationService>(sp => new InvitationClient(
            new HttpClient { Timeout = TimeSpan.FromSeconds(90) },
            sp.GetRequiredService<SyncOptions>(),
            sp.GetRequiredService<IAccountService>()));

        // US-067 : ce que je vois des équipes rejointes, gardé sur l'appareil pour le hors ligne.
        services.TryAddSingleton<ISharedViewService>(sp => new SharedViewService(
            sp.GetRequiredService<IInvitationService>(),
            sp.GetRequiredService<IDocumentStore>(),
            sp.GetRequiredService<IAccountService>()));

        // US-031 : mes notifications, gardées sur l'appareil pour le hors ligne.
        services.TryAddSingleton<INotificationFeed>(sp => new NotificationFeed(
            sp.GetRequiredService<IInvitationService>(),
            sp.GetRequiredService<IDocumentStore>(),
            sp.GetRequiredService<IAccountService>()));

        // US-071 : le lien complet d'une invitation, gardé sur l'appareil qui l'a créé (le serveur n'en a que l'empreinte).
        services.TryAddSingleton<IInvitationLinkVault>(sp => new InvitationLinkVault(
            sp.GetRequiredService<IDocumentStore>(),
            sp.GetRequiredService<IAccountService>()));

        // US-070 (lot 4) : les liens entre l'équipe partagée et le répertoire, et les modifications faites hors ligne.
        services.TryAddSingleton<ISharedLinkStore>(sp => new SharedLinkStore(
            sp.GetRequiredService<IDocumentStore>(),
            sp.GetRequiredService<IAccountService>()));
        services.TryAddSingleton<ISharedEditQueue>(sp => new SharedEditQueue(
            sp.GetRequiredService<IInvitationService>(),
            sp.GetRequiredService<IDocumentStore>(),
            sp.GetRequiredService<IAccountService>(),
            sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}
