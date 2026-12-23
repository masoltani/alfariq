using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Storage;

namespace AlFariq.Client.Core.Invitations;

/// <summary>
/// <see cref="IInvitationLinkVault"/> dans le magasin technique de l'appareil, sous l'identifiant du compte et celui de
/// l'invitation. Le magasin n'a pas de suppression : oublier écrit « null ». Garder une copie est un confort, jamais une
/// condition : si le stockage refuse, la création du lien réussit quand même.
/// </summary>
public sealed class InvitationLinkVault : IInvitationLinkVault
{
    private readonly IDocumentStore _store;
    private readonly IAccountService _account;

    public InvitationLinkVault(IDocumentStore store, IAccountService account)
    {
        _store = store;
        _account = account;
    }

    private string? UserId => _account.Session is { UserId: { Length: > 0 } userId } ? userId : null;

    private string? Key(Guid invitationId) => UserId is { } userId ? $"invite-link:{userId}:{invitationId:N}" : null;

    public async Task SaveAsync(Guid invitationId, string link, CancellationToken cancellationToken = default)
    {
        if (Key(invitationId) is not { } key || string.IsNullOrWhiteSpace(link))
        {
            return;
        }

        await WriteAsync(key, JsonSerializer.Serialize(link));
    }

    public async Task<string?> GetAsync(Guid invitationId, CancellationToken cancellationToken = default)
    {
        if (Key(invitationId) is not { } key)
        {
            return null;
        }

        try
        {
            var json = await _store.GetAsync(LocalSchema.MetaStore, key);
            return json is null ? null : JsonSerializer.Deserialize<string?>(json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task ForgetAsync(Guid invitationId, CancellationToken cancellationToken = default)
    {
        if (Key(invitationId) is { } key)
        {
            await WriteAsync(key, "null");
        }
    }

    private async Task WriteAsync(string key, string json)
    {
        try
        {
            await _store.PutAsync(LocalSchema.MetaStore, key, json);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Pas de copie locale cette fois.
        }
    }
}
