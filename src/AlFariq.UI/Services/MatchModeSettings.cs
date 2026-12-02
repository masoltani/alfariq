using AlFariq.Domain;

namespace AlFariq.UI.Services;

/// <summary>
/// Les types de match proposés à la création (US-033) : les deux, ou un seul. Réglage de l'appareil, comme le
/// thème : il n'entre pas dans la sauvegarde et ne change aucun match existant.
/// </summary>
public sealed class MatchModeSettings
{
    private readonly ShellInterop _interop;
    private bool _loaded;

    public MatchModeSettings(ShellInterop interop) => _interop = interop;

    public MatchModeChoice Choice { get; private set; } = MatchModeChoice.Both;

    public event Action? Changed;

    /// <summary>Lit le réglage une seule fois ; en cas d'échec, les deux modes restent proposés.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        try
        {
            Choice = MatchModes.ParseChoice(await _interop.InvokeAsync<string?>("getMatchModes"));
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            Choice = MatchModeChoice.Both;
        }

        _loaded = true;
        Changed?.Invoke();
    }

    public async Task SetAsync(MatchModeChoice choice)
    {
        Choice = choice;
        _loaded = true;
        await _interop.InvokeVoidAsync("setMatchModes", MatchModes.ToKey(choice));
        Changed?.Invoke();
    }
}
