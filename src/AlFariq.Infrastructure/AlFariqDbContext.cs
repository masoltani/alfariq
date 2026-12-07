using Microsoft.EntityFrameworkCore;

namespace AlFariq.Infrastructure;

/// <summary>
/// La base de l'application. Tout vit dans le schéma <see cref="SchemaName"/>, et non dans <c>public</c> : Supabase
/// expose <c>public</c> à son API REST, alors que ce schéma n'est atteint que par l'API de l'application.
/// </summary>
/// <remarks>
/// Les entités arrivent avec les US de R1 (comptes, synchronisation). Chaque table ajoutée active la sécurité au niveau
/// des lignes (RLS) avec refus par défaut (spécifications techniques, § 4.3).
/// </remarks>
public sealed class AlFariqDbContext : DbContext
{
    public const string SchemaName = "alfariq";

    /// <summary>La table qui liste les migrations déjà appliquées.</summary>
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public AlFariqDbContext(DbContextOptions<AlFariqDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
    }
}
