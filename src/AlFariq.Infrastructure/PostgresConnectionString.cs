using Npgsql;

namespace AlFariq.Infrastructure;

/// <summary>
/// Les hébergeurs (Supabase, Render) donnent l'adresse de la base sous forme d'URL
/// <c>postgresql://utilisateur:mot-de-passe@hôte:port/base</c> ; Npgsql attend des paires clé=valeur.
/// </summary>
public static class PostgresConnectionString
{
    private const int DefaultPort = 5432;

    /// <summary>
    /// Convertit une URL PostgreSQL en chaîne Npgsql ; une chaîne déjà au format clé=valeur est rendue telle quelle.
    /// Sauf indication contraire dans l'URL (<c>?sslmode=</c>), TLS est exigé hors de la machine locale.
    /// </summary>
    /// <exception cref="ArgumentException">Valeur vide ou URL incomplète (hôte, utilisateur, base).</exception>
    public static string Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("L'adresse de la base est vide.", nameof(value));
        }

        var trimmed = value.Trim();
        return IsUrl(trimmed) ? FromUrl(trimmed) : trimmed;
    }

    /// <summary>Vrai pour une valeur qui commence par <c>postgres://</c> ou <c>postgresql://</c>.</summary>
    public static bool IsUrl(string value) =>
        value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase);

    private static string FromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            throw new ArgumentException("L'adresse de la base n'est pas une URL PostgreSQL valide.", nameof(url));
        }

        var database = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
        var credentials = uri.UserInfo.Split(':', 2);
        var user = Uri.UnescapeDataString(credentials[0]);
        if (database.Length == 0 || user.Length == 0)
        {
            throw new ArgumentException("L'URL doit contenir l'utilisateur et le nom de la base.", nameof(url));
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : DefaultPort,
            Database = database,
            Username = user,
            SslMode = IsLocal(uri.Host) ? SslMode.Prefer : SslMode.Require,
        };

        if (credentials.Length == 2)
        {
            builder.Password = Uri.UnescapeDataString(credentials[1]);
        }

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) && parts.Length == 2
                && Enum.TryParse<SslMode>(Uri.UnescapeDataString(parts[1]), ignoreCase: true, out var mode))
            {
                builder.SslMode = mode;
            }
        }

        return builder.ConnectionString;
    }

    private static bool IsLocal(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host is "127.0.0.1" or "::1" or "[::1]";
}
