using AlFariq.Domain;
using Microsoft.AspNetCore.Components;

namespace AlFariq.UI.Services;

/// <summary>
/// Calendrier d'affichage des dates (US-018). Il est lu au démarrage ; le changer l'enregistre puis recharge l'appli.
/// Les données ne changent pas : les dates restent enregistrées en grégorien.
/// </summary>
public sealed class CalendarService
{
    private readonly ShellInterop _interop;
    private readonly NavigationManager _navigation;

    public CalendarService(ShellInterop interop, NavigationManager navigation)
    {
        _interop = interop;
        _navigation = navigation;
    }

    public CalendarSystem Current => DateFormatter.Calendar;

    public async Task SetAsync(CalendarSystem calendar)
    {
        if (calendar == Current)
        {
            return;
        }

        await _interop.InvokeVoidAsync("setCalendar", DateFormatter.ToKey(calendar));
        _navigation.NavigateTo(_navigation.Uri, forceLoad: true);
    }
}
