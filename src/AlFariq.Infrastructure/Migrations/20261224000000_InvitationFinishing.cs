using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Finitions des liens d'invitation (US-071) : le rôle que prend la personne qui entre par le lien (équipe) et le décalage
/// horaire de l'organisateur, pour que l'aperçu montre la date à son heure et non en UTC. Les liens existants sont des
/// liens de joueur, sans décalage connu.
/// </summary>
public partial class InvitationFinishing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE alfariq.invitations ADD COLUMN role text NOT NULL DEFAULT 'Player'");
        migrationBuilder.Sql(
            "ALTER TABLE alfariq.invitations ADD CONSTRAINT ck_invitations_role CHECK (role IN ('Player', 'Organizer', 'Coach'))");
        migrationBuilder.Sql("ALTER TABLE alfariq.invitations ADD COLUMN starts_offset_minutes integer NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE alfariq.invitations DROP COLUMN IF EXISTS starts_offset_minutes");
        migrationBuilder.Sql("ALTER TABLE alfariq.invitations DROP CONSTRAINT IF EXISTS ck_invitations_role");
        migrationBuilder.Sql("ALTER TABLE alfariq.invitations DROP COLUMN IF EXISTS role");
    }
}
