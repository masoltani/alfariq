using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Application.Sharing;
using AlFariq.Client.Core.Storage;

namespace AlFariq.Client.Core.Sharing;

/// <summary>
/// <see cref="ISharedLinkStore"/> dans le magasin technique de l'appareil, sous le compte et l'équipe : jamais
/// synchronisé, jamais lu par un autre compte. Sans compte connecté, rien n'est gardé.
/// </summary>
public sealed class SharedLinkStore : ISharedLinkStore
{
    private readonly IDocumentStore _store;
    private readonly IAccountService _account;

    public SharedLinkStore(IDocumentStore store, IAccountService account)
    {
        _store = store;
        _account = account;
    }

    private string? Key(Guid teamId) =>
        _account.Session is { UserId: { Length: > 0 } userId } ? $"shared-links:{userId}:{teamId:N}" : null;

    public async Task<SharedLinks> LoadAsync(Guid teamId, CancellationToken cancellationToken = default)
    {
        if (Key(teamId) is not { } key)
        {
            return new SharedLinks();
        }

        try
        {
            var json = await _store.GetAsync(LocalSchema.MetaStore, key);
            return json is null ? new SharedLinks() : LocalJson.Deserialize<SharedLinks>(json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new SharedLinks();
        }
    }

    public async Task SaveAsync(Guid teamId, SharedLinks links, CancellationToken cancellationToken = default)
    {
        if (Key(teamId) is not { } key)
        {
            return;
        }

        try
        {
            await _store.PutAsync(LocalSchema.MetaStore, key, LocalJson.Serialize(links));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Sans les liens, les noms et les dates servent de repère à la prochaine lecture.
        }
    }
}
