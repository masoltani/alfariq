using System.Text.Json;
using AlFariq.Application.Auth;
using AlFariq.Application.Invitations;
using AlFariq.Client.Core.Storage;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Invitations;

/// <summary>
/// Ce que je vois des équipes que j'ai rejointes (US-067). Chaque lecture réussie est gardée dans le magasin technique
/// de l'appareil, sous l'identifiant du compte : sans réseau, le dernier instantané reçu reste consultable, et un autre
/// compte sur le même appareil ne voit pas celui-ci. Ce magasin n'est pas synchronisé.
/// </summary>
public sealed class SharedViewService : ISharedViewService
{
    private readonly IInvitationService _invitations;
    private readonly IDocumentStore _store;
    private readonly IAccountService _account;

    public SharedViewService(IInvitationService invitations, IDocumentStore store, IAccountService account)
    {
        _invitations = invitations;
        _store = store;
        _account = account;
    }

    public async Task<SharedResult<JoinedList>> JoinedAsync(CancellationToken cancellationToken = default)
    {
        var result = await _invitations.JoinedAsync(cancellationToken);
        var key = Key("joined");
        if (result.Succeeded)
        {
            await SaveAsync(key, result.Value!);
            return SharedResult<JoinedList>.Success(result.Value!);
        }

        return await FallbackAsync<JoinedList>(result.Problem!.Value, key);
    }

    public async Task<SharedResult<SharedTeam>> TeamAsync(
        Guid invitationId, CancellationToken cancellationToken = default)
    {
        var result = await _invitations.GetSharedTeamAsync(invitationId, cancellationToken);
        var key = Key($"team:{invitationId}");
        if (result.Succeeded)
        {
            await SaveAsync(key, result.Value!);
            return SharedResult<SharedTeam>.Success(result.Value!);
        }

        // Le serveur dit que je n'en fais plus partie : ce que j'avais gardé n'a plus lieu d'être.
        if (result.Problem == InvitationProblem.NotFound)
        {
            await ClearAsync(key);
            return SharedResult<SharedTeam>.Failure(InvitationProblem.NotFound);
        }

        return await FallbackAsync<SharedTeam>(result.Problem!.Value, key);
    }

    public async Task<SharedResult<SharedMatchView>> MatchAsync(
        Guid invitationId, CancellationToken cancellationToken = default)
    {
        var result = await _invitations.GetSharedMatchAsync(invitationId, cancellationToken);
        var key = Key($"match:{invitationId}");
        if (result.Succeeded)
        {
            await SaveAsync(key, result.Value!);
            return SharedResult<SharedMatchView>.Success(result.Value!);
        }

        if (result.Problem == InvitationProblem.NotFound)
        {
            await ClearAsync(key);
            return SharedResult<SharedMatchView>.Failure(InvitationProblem.NotFound);
        }

        return await FallbackAsync<SharedMatchView>(result.Problem!.Value, key);
    }

    public async Task<InvitationResult<MatchRsvp>> RespondAsync(
        Guid invitationId, RsvpAnswer answer, CancellationToken cancellationToken = default)
    {
        var result = await _invitations.RespondAsync(invitationId, answer, cancellationToken);
        if (result.Succeeded)
        {
            // La copie gardée suit la réponse : hors ligne, on revoit ce qu'on vient de répondre.
            var key = Key($"match:{invitationId}");
            if (await LoadAsync<SharedMatchView>(key) is { } cached)
            {
                await SaveAsync(key, cached with { Rsvp = result.Value });
            }
        }

        return result;
    }

    public async Task<InvitationResult<bool>> LeaveAsync(
        Guid invitationId, CancellationToken cancellationToken = default)
    {
        var result = await _invitations.LeaveAsync(invitationId, cancellationToken);

        // « Introuvable » veut dire que je n'étais déjà plus membre : le résultat est le même, on nettoie.
        if (result.Succeeded || result.Problem == InvitationProblem.NotFound)
        {
            await ClearAsync(Key($"team:{invitationId}"));
            await ClearAsync(Key($"match:{invitationId}"));
            var joinedKey = Key("joined");
            if (await LoadAsync<JoinedList>(joinedKey) is { } joined)
            {
                await SaveAsync(
                    joinedKey,
                    new JoinedList(joined.Items.Where(item => item.InvitationId != invitationId).ToList()));
            }
        }

        return result;
    }

    // Les problèmes de réseau ou de serveur n'effacent rien : on montre ce qu'on avait, signalé comme tel.
    private async Task<SharedResult<T>> FallbackAsync<T>(InvitationProblem problem, string? key)
        where T : class
    {
        if (problem is InvitationProblem.Offline or InvitationProblem.Server or InvitationProblem.TooMany
            or InvitationProblem.Unauthorized or InvitationProblem.Unavailable
            && key is not null
            && await LoadAsync<T>(key) is { } cached)
        {
            return SharedResult<T>.Success(cached, fromCache: true);
        }

        return SharedResult<T>.Failure(problem);
    }

    // Sans compte connecté, il n'y a pas de clé : rien n'est lu ni écrit.
    private string? Key(string name) =>
        _account.Session is { UserId: { Length: > 0 } userId } ? $"shared:{userId}:{name}" : null;

    private async Task<T?> LoadAsync<T>(string? key)
        where T : class
    {
        if (key is null)
        {
            return null;
        }

        try
        {
            var json = await _store.GetAsync(LocalSchema.MetaStore, key);
            return json is null ? null : LocalJson.Deserialize<T>(json);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            // Effacé (« null ») ou illisible : comme s'il n'y avait rien.
            return null;
        }
    }

    // Garder une copie est un confort : si le stockage refuse, la lecture réussie reste valable.
    private async Task SaveAsync<T>(string? key, T value)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            await _store.PutAsync(LocalSchema.MetaStore, key, LocalJson.Serialize(value));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Pas de copie locale cette fois.
        }
    }

    // Le magasin n'a pas de suppression : « null » tient lieu d'absence.
    private async Task ClearAsync(string? key)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            await _store.PutAsync(LocalSchema.MetaStore, key, "null");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Rien à effacer si le stockage refuse.
        }
    }
}
