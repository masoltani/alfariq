namespace AlFariq.Client.Core.Auth;

/// <summary>
/// Où se trouve Supabase Auth. L'adresse du projet et la clé « publishable » sont publiques par conception
/// (elles sont visibles dans le navigateur) : elles ne sont pas des secrets. La clé « secret » / « service_role »
/// n'a rien à faire ici.
/// </summary>
public sealed class AuthOptions
{
    /// <summary>Adresse du projet, par exemple <c>https://abcdefgh.supabase.co</c>.</summary>
    public string? SupabaseUrl { get; set; }

    /// <summary>Clé publique du projet (« publishable key », ou ancienne clé « anon »).</summary>
    public string? PublishableKey { get; set; }

    /// <summary>
    /// Page de l'appli où Supabase renvoie après un lien d'e-mail (ex. <c>https://site/alfariq/compte/lien</c>).
    /// Elle doit figurer dans les « Redirect URLs » du projet. Absente : Supabase utilise sa « Site URL ».
    /// </summary>
    public string? RedirectUrl { get; set; }

    public bool IsConfigured => BaseUri is not null && !string.IsNullOrWhiteSpace(PublishableKey);

    /// <summary>L'adresse du projet si elle est une URL http(s) valide, sinon <c>null</c>.</summary>
    public Uri? BaseUri =>
        Uri.TryCreate(SupabaseUrl?.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "http"
            ? uri
            : null;

    /// <summary>Adresse d'un point d'entrée de Supabase Auth, par exemple <c>token?grant_type=password</c>.</summary>
    public Uri Endpoint(string path)
    {
        var baseUri = BaseUri ?? throw new InvalidOperationException("Supabase n'est pas configuré.");
        return new Uri($"{baseUri.GetLeftPart(UriPartial.Authority)}/auth/v1/{path}");
    }
}
