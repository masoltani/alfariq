using AlFariq.Domain;
using Microsoft.AspNetCore.Components;

namespace AlFariq.UI.Services;

/// <summary>
/// Langue d'affichage (US-018). La culture est appliquée au démarrage ; changer de langue l'enregistre puis recharge
/// l'appli (les données ne bougent pas, et tout est servi par le cache hors ligne).
/// </summary>
public sealed class LanguageService
{
    private readonly ShellInterop _interop;
    private readonly NavigationManager _navigation;

    public LanguageService(ShellInterop interop, NavigationManager navigation)
    {
        _interop = interop;
        _navigation = navigation;
    }

    /// <summary>La langue en cours, celle de la culture d'affichage.</summary>
    public AppLanguage Current => AppLanguage.From(System.Globalization.CultureInfo.CurrentUICulture.Name);

    public async Task SetAsync(AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        if (language.Code == Current.Code)
        {
            return;
        }

        await _interop.InvokeVoidAsync("setLanguage", language.Code);
        _navigation.NavigateTo(_navigation.Uri, forceLoad: true);
    }
}
