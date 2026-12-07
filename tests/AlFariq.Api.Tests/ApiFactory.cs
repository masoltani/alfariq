using Microsoft.AspNetCore.Mvc.Testing;

namespace AlFariq.Api.Tests;

/// <summary>L'API lancée en mémoire, sans base : DATABASE_URL est vidée même si la machine en définit une.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public ApiFactory()
    {
        Environment.SetEnvironmentVariable("DATABASE_URL", null);
        Environment.SetEnvironmentVariable("RENDER_GIT_COMMIT", "abc123def");
    }
}
