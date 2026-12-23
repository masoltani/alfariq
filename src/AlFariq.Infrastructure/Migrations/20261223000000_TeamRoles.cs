using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Les rôles des membres d'une équipe (US-069), écrits en SQL et lus par <c>PostgresInvitationStore</c>. Le rôle est
/// donné par le propriétaire de l'équipe et lu ici, jamais dans l'instantané qu'il publie. Pas de ligne : joueur. Le
/// rôle de président n'y figure pas : le propriétaire de l'équipe en est le président. Sécurité au niveau des lignes
/// (RLS) sans politique, comme les autres tables : seule l'API y accède.
/// </summary>
public partial class TeamRoles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.team_roles (
                owner_id uuid NOT NULL,
                team_id uuid NOT NULL,
                user_id uuid NOT NULL,
                role text NOT NULL,
                updated_at timestamptz NOT NULL,
                CONSTRAINT pk_team_roles PRIMARY KEY (owner_id, team_id, user_id),
                CONSTRAINT ck_team_roles_role CHECK (role IN ('Player', 'Organizer', 'Coach'))
            )
            """);
        migrationBuilder.Sql("CREATE INDEX ix_team_roles_user ON alfariq.team_roles (user_id)");
        migrationBuilder.Sql("ALTER TABLE alfariq.team_roles ENABLE ROW LEVEL SECURITY");
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                    REVOKE ALL ON alfariq.team_roles FROM anon;
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                    REVOKE ALL ON alfariq.team_roles FROM authenticated;
                END IF;
            END
            $$
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.team_roles");
}
