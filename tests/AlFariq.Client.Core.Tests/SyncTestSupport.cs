using System.Net;
using System.Text.Json;
using AlFariq.Application;
using AlFariq.Application.Auth;
using AlFariq.Application.Sync;
using AlFariq.Client.Core.Storage;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;

namespace AlFariq.Client.Core.Tests;

/// <summary>Un compte réglable pour les tests de synchronisation.</summary>
internal sealed class FakeAccount : IAccountService
{
    public bool IsConfigured => true;

    public AuthSession? Session { get; set; } =
        new("access", "refresh", new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), "user-1", "a@b.fr");

    /// <summary>Le jeton rendu ; null pour un jeton expiré qu'on ne peut pas renouveler.</summary>
    public string? Token { get; set; } = "token";

    public event Action? Changed
    {
        add { }
        remove { }
    }

    public Task<string?> GetAccessTokenAsync() => Task.FromResult(Session is null ? null : Token);

    public Task InitializeAsync() => Task.CompletedTask;

    public Task RefreshIfNeededAsync() => Task.CompletedTask;

    public Task SignOutAsync() => throw new NotSupportedException();

    public Task<AuthResult> SignUpAsync(string email, string password) => throw new NotSupportedException();

    public Task<AuthResult> ConfirmSignUpAsync(string email, string code) => throw new NotSupportedException();

    public Task<AuthResult> SignInAsync(string email, string password) => throw new NotSupportedException();

    public Task<AuthResult> RequestSignInCodeAsync(string email) => throw new NotSupportedException();

    public Task<AuthResult> SignInWithCodeAsync(string email, string code) => throw new NotSupportedException();

    public Task<AuthResult> RequestPasswordResetAsync(string email) => throw new NotSupportedException();

    public Task<AuthResult> ResetPasswordAsync(string email, string code, string newPassword) =>
        throw new NotSupportedException();

    public Task<AuthResult> SignInWithLinkAsync(AuthLink link) => throw new NotSupportedException();

    public Task<AuthResult> ChangePasswordAsync(string newPassword) => throw new NotSupportedException();
}

/// <summary>Tout ce qu'il faut pour essayer la synchronisation : stockage, faux serveur, faux compte.</summary>
internal sealed class SyncHarness : IDisposable
{
    public static readonly DateTimeOffset T1 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset T2 = T1.AddHours(1);
    public static readonly DateTimeOffset T3 = T1.AddHours(2);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <param name="apiUrl">Adresse de l'API ; vide pour une installation sans synchronisation.</param>
    /// <param name="attached">Vrai (par défaut) si l'appareil est déjà rattaché au compte (US-023).</param>
    public SyncHarness(string? apiUrl = "https://api.example", bool attached = true, IProfileMerger? profiles = null)
    {
        var options = new SyncOptions { ApiUrl = apiUrl };
        State = new SyncStateStore(Store);
        if (attached)
        {
            // Le stockage en mémoire termine tout de suite : rien à attendre.
            State.SaveAsync(new SyncSnapshot { UserId = Account.Session!.UserId }).GetAwaiter().GetResult();
        }

        Service = new SyncService(
            Store,
            State,
            new SyncApiClient(new HttpClient(Handler), options),
            Account,
            options,
            new LocalChanges(),
            Clock,
            profiles);
        RespondApplied();
    }

    public InMemoryDocumentStore Store { get; } = new();

    public StubHttpHandler Handler { get; } = new();

    public FakeClock Clock { get; } = new();

    public FakeAccount Account { get; } = new();

    public SyncStateStore State { get; }

    public SyncService Service { get; }

    public SyncRequest Request(int index = -1) =>
        JsonSerializer.Deserialize<SyncRequest>(
            Handler.Requests[index < 0 ? Handler.Requests.Count + index : index].Body!, Web)!;

    public static JsonElement Payload(
        Guid id, DateTimeOffset updatedAt, string name = "Ali", DateTimeOffset? deletedAt = null)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = name,
            ["createdAt"] = updatedAt,
            ["updatedAt"] = updatedAt,
            ["deletedAt"] = deletedAt,
        });
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static SyncRecord Record(
        Guid id,
        DateTimeOffset updatedAt,
        string name = "Ali",
        long version = 1,
        DateTimeOffset? deletedAt = null) =>
        new(SyncStores.Players, id, updatedAt, deletedAt, Payload(id, updatedAt, name, deletedAt), version);

    /// <summary>Écrit un joueur dans le stockage local, comme le ferait le dépôt.</summary>
    public Task PutAsync(
        Guid id, DateTimeOffset updatedAt, string name = "Ali", DateTimeOffset? deletedAt = null) =>
        Store.PutAsync(
            SyncStores.Players, id.ToString("D"), Payload(id, updatedAt, name, deletedAt).GetRawText());

    public async Task<JsonElement> ReadAsync(Guid id)
    {
        var json = await Store.GetAsync(SyncStores.Players, id.ToString("D"));
        using var document = JsonDocument.Parse(json!);
        return document.RootElement.Clone();
    }

    public static HttpResponseMessage Ok(SyncResponse response) =>
        StubHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(response, Web));

    public static SyncResponse Reply(
        IReadOnlyList<SyncResult>? results = null,
        IReadOnlyList<SyncRecord>? changes = null,
        long cursor = 0,
        bool hasMore = false,
        bool reset = false) =>
        new(results ?? [], changes ?? [], cursor, hasMore, reset);

    /// <summary>Le serveur accepte tout ce qui lui est envoyé.</summary>
    public void RespondApplied() => Respond(request => Reply(
        results: request.Changes
            .Select(change => new SyncResult(change.Store, change.Id, SyncOutcome.Applied, null))
            .ToList()));

    public void Respond(Func<SyncRequest, SyncResponse> reply) =>
        Handler.Respond = recorded =>
            Ok(reply(JsonSerializer.Deserialize<SyncRequest>(recorded.Body!, Web)!));

    public void Dispose() => Service.Dispose();
}
