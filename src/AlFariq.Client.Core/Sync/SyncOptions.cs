namespace AlFariq.Client.Core.Sync;

/// <summary>Où joindre l'API de synchronisation (US-022). Valeur publique, remplie au déploiement.</summary>
public sealed class SyncOptions
{
    /// <summary>Adresse de l'API, par exemple <c>https://alfariq-api-test.onrender.com</c>.</summary>
    public string? ApiUrl { get; init; }

    /// <summary>Vrai si l'adresse est renseignée et valide ; sinon la synchronisation est désactivée.</summary>
    public bool IsConfigured => BaseUri is not null;

    public Uri? BaseUri => Uri.TryCreate(ApiUrl?.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        ? uri
        : null;

    public Uri Endpoint(string path) => new(
        BaseUri ?? throw new InvalidOperationException("L'adresse de l'API n'est pas renseignée."),
        path.TrimStart('/'));
}
