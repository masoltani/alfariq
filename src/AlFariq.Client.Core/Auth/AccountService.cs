using AlFariq.Application.Auth;

namespace AlFariq.Client.Core.Auth;

/// <summary>
/// Le compte de l'utilisateur (US-021). Règles :
/// <list type="bullet">
/// <item>la session est gardée sur l'appareil et renouvelée avant son expiration, sans action de l'utilisateur ;</item>
/// <item>hors ligne, un renouvellement qui échoue pour cause de réseau ne déconnecte jamais ;</item>
/// <item>seul un jeton de renouvellement refusé par Supabase déconnecte (compte supprimé, session révoquée) ;</item>
/// <item>se déconnecter marche sans réseau et ne touche pas aux données locales.</item>
/// </list>
/// </summary>
public sealed class AccountService : IAccountService, IDisposable
{
    /// <summary>On renouvelle quand il reste moins que cela avant l'expiration du jeton d'accès.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    /// <summary>Attente avant un nouvel essai quand le renouvellement a échoué (réseau, serveur).</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan MinimumDelay = TimeSpan.FromSeconds(5);

    private readonly SupabaseAuthClient _client;
    private readonly ISessionStore _store;
    private readonly AuthOptions _options;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private ITimer? _timer;
    private bool _initialized;
    private bool _refreshFailed;

    public AccountService(
        SupabaseAuthClient client, ISessionStore store, AuthOptions options, TimeProvider time)
    {
        _client = client;
        _store = store;
        _options = options;
        _time = time;
    }

    public bool IsConfigured => _options.IsConfigured;

    public AuthSession? Session { get; private set; }

    public bool IsSignedIn => Session is not null;

    public event Action? Changed;

    public async Task InitializeAsync()
    {
        if (_initialized || !IsConfigured)
        {
            return;
        }

        _initialized = true;
        Session = await _store.LoadAsync();
        ScheduleRefresh();
        Changed?.Invoke();
        await RefreshIfNeededAsync();
    }

    public async Task<AuthResult> SignUpAsync(string email, string password)
    {
        var call = await _client.SignUpAsync(AuthInput.NormalizeEmail(email), password);
        return call.Error is { } error ? AuthResult.Failed(error) : await Complete(call, AuthResult.Sent);
    }

    public async Task<AuthResult> ConfirmSignUpAsync(string email, string code) =>
        await Finish(await _client.VerifyAsync("signup", AuthInput.NormalizeEmail(email), code));

    public async Task<AuthResult> SignInAsync(string email, string password) =>
        await Finish(await _client.SignInWithPasswordAsync(AuthInput.NormalizeEmail(email), password));

    public async Task<AuthResult> RequestSignInCodeAsync(string email)
    {
        var call = await _client.SendCodeAsync(AuthInput.NormalizeEmail(email));

        // Une adresse inconnue donne la même réponse qu'une adresse connue : on ne révèle pas quels comptes existent.
        return call.Error is null or AuthError.UnknownAccount ? AuthResult.Sent : AuthResult.Failed(call.Error.Value);
    }

    public async Task<AuthResult> SignInWithCodeAsync(string email, string code) =>
        await Finish(await _client.VerifyAsync("email", AuthInput.NormalizeEmail(email), code));

    public async Task<AuthResult> RequestPasswordResetAsync(string email)
    {
        var call = await _client.RecoverAsync(AuthInput.NormalizeEmail(email));
        return call.Error is null or AuthError.UnknownAccount ? AuthResult.Sent : AuthResult.Failed(call.Error.Value);
    }

    public async Task<AuthResult> ResetPasswordAsync(string email, string code, string newPassword)
    {
        var verified = await _client.VerifyAsync("recovery", AuthInput.NormalizeEmail(email), code);
        if (verified.Error is { } error)
        {
            return AuthResult.Failed(error);
        }

        if (verified.Session is not { } session)
        {
            return AuthResult.Failed(AuthError.Unknown);
        }

        var updated = await _client.UpdatePasswordAsync(session.AccessToken, newPassword);
        if (updated.Error is { } updateError)
        {
            // Le code est consommé : on ne garde pas une session ouverte avec l'ancien mot de passe.
            return AuthResult.Failed(updateError);
        }

        await SetSessionAsync(session);
        return AuthResult.SignedIn;
    }

    public async Task<AuthResult> SignInWithLinkAsync(AuthLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        // Lien périmé ou déjà utilisé : Supabase renvoie l'erreur dans l'adresse, sans session.
        if (link.IsError || !link.HasSession)
        {
            return AuthResult.Failed(
                link.IsError && link.ErrorCode is not ("access_denied" or "otp_expired")
                    ? AuthError.Unknown
                    : AuthError.InvalidCode);
        }

        return await Finish(await _client.CompleteLinkAsync(link));
    }

    public async Task<AuthResult> ChangePasswordAsync(string newPassword)
    {
        var token = await GetAccessTokenAsync();
        if (token is null)
        {
            return AuthResult.Failed(AuthError.SessionExpired);
        }

        var call = await _client.UpdatePasswordAsync(token, newPassword);
        return call.Error is { } error ? AuthResult.Failed(error) : AuthResult.SignedIn;
    }

    public async Task RefreshIfNeededAsync()
    {
        if (Session is null || !IsConfigured)
        {
            return;
        }

        await _refreshGate.WaitAsync();
        try
        {
            // Plusieurs appels simultanés (minuteur, retour du réseau, API) : seul le premier renouvelle.
            if (Session is not { } current || IsFresh(current))
            {
                return;
            }

            var call = await _client.RefreshAsync(current.RefreshToken);
            if (call.Session is { } renewed)
            {
                _refreshFailed = false;
                await SetSessionAsync(renewed);
            }
            else if (call.Error == AuthError.SessionExpired)
            {
                await EndSessionAsync();
            }
            else
            {
                // Hors ligne ou serveur indisponible : la session est conservée, on réessaiera.
                _refreshFailed = true;
                ScheduleRefresh();
            }
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public async Task SignOutAsync()
    {
        var token = Session?.AccessToken;
        await EndSessionAsync();
        if (token is not null)
        {
            // Au mieux : sans réseau, la session reste valable côté serveur jusqu'à son expiration.
            await _client.SignOutAsync(token);
        }
    }

    public async Task<string?> GetAccessTokenAsync()
    {
        await RefreshIfNeededAsync();
        return Session is { } session && session.ExpiresAt > _time.GetUtcNow() ? session.AccessToken : null;
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _refreshGate.Dispose();
    }

    private bool IsFresh(AuthSession session) => session.ExpiresAt - _time.GetUtcNow() > RefreshMargin;

    private async Task<AuthResult> Finish(AuthCall call) =>
        call.Error is { } error ? AuthResult.Failed(error) : await Complete(call, AuthResult.Failed(AuthError.Unknown));

    private async Task<AuthResult> Complete(AuthCall call, AuthResult whenNoSession)
    {
        if (call.Session is not { } session)
        {
            return whenNoSession;
        }

        await SetSessionAsync(session);
        return AuthResult.SignedIn;
    }

    private async Task SetSessionAsync(AuthSession session)
    {
        Session = session;
        await _store.SaveAsync(session);
        ScheduleRefresh();
        Changed?.Invoke();
    }

    private async Task EndSessionAsync()
    {
        Session = null;
        _refreshFailed = false;
        _timer?.Dispose();
        _timer = null;
        await _store.ClearAsync();
        Changed?.Invoke();
    }

    private void ScheduleRefresh()
    {
        _timer?.Dispose();
        _timer = null;
        if (Session is not { } session)
        {
            return;
        }

        var delay = _refreshFailed
            ? RetryDelay
            : session.ExpiresAt - _time.GetUtcNow() - RefreshMargin + TimeSpan.FromSeconds(1);
        if (delay < MinimumDelay)
        {
            delay = MinimumDelay;
        }

        _timer = _time.CreateTimer(_ => _ = RefreshFromTimerAsync(), null, delay, Timeout.InfiniteTimeSpan);
    }

    private async Task RefreshFromTimerAsync()
    {
        try
        {
            await RefreshIfNeededAsync();

            // Si le minuteur s'est déclenché un peu tôt, le jeton est encore « frais » : on reprogramme.
            ScheduleRefresh();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
        }
    }
}
