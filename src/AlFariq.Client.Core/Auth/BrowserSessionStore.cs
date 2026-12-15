using System.Text.Json;
using AlFariq.Application.Auth;
using Microsoft.JSInterop;

namespace AlFariq.Client.Core.Auth;

/// <summary>
/// Session gardée dans le <c>localStorage</c> du navigateur. Les jetons y sont lisibles par tout script de la même
/// origine : l'appli n'en charge aucun script extérieur, et la déconnexion les efface.
/// </summary>
public sealed class BrowserSessionStore : ISessionStore
{
    public const string StorageKey = "alfariq.session";

    private readonly IJSRuntime _js;

    public BrowserSessionStore(IJSRuntime js) => _js = js;

    public async Task<AuthSession?> LoadAsync()
    {
        try
        {
            var json = await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var session = JsonSerializer.Deserialize<AuthSession>(json);
            return session is { AccessToken.Length: > 0, RefreshToken.Length: > 0 } ? session : null;
        }
        catch (Exception exception) when (exception is JSException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task SaveAsync(AuthSession session)
    {
        try
        {
            await _js.InvokeVoidAsync("localStorage.setItem", StorageKey, JsonSerializer.Serialize(session));
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // Stockage bloqué (navigation privée...) : la session reste valable tant que l'onglet est ouvert.
        }
    }

    public async Task ClearAsync()
    {
        try
        {
            await _js.InvokeVoidAsync("localStorage.removeItem", StorageKey);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // Rien à effacer si le stockage est inaccessible.
        }
    }
}
