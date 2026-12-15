using AlFariq.Application.Auth;
using AlFariq.Client.Core.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AlFariq.Client.Core;

public static class AuthDependencyInjection
{
    /// <summary>
    /// Enregistre le compte (US-021). Sans adresse ni clé Supabase, le compte est « non configuré » et l'interface
    /// le masque : l'appli reste entièrement utilisable sans compte.
    /// </summary>
    public static IServiceCollection AddAlFariqAccount(this IServiceCollection services, AuthOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(options);
        services.TryAddSingleton<ISessionStore, BrowserSessionStore>();
        services.TryAddSingleton(sp => new SupabaseAuthClient(
            new HttpClient { Timeout = TimeSpan.FromSeconds(20) },
            sp.GetRequiredService<AuthOptions>(),
            sp.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<AccountService>();
        services.TryAddSingleton<IAccountService>(sp => sp.GetRequiredService<AccountService>());
        return services;
    }
}
