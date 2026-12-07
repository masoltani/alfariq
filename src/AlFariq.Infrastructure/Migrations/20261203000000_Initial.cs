using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Première migration (US-020) : crée le schéma <c>alfariq</c>, qui contiendra toutes les tables de l'application.
/// Les tables arrivent avec les US de R1.
/// </summary>
public partial class Initial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "alfariq");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Rien à défaire : le schéma contient aussi la table de l'historique des migrations.
    }
}
