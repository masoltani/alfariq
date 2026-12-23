using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// L'effectif partagé d'une équipe, géré sur le serveur (US-070, lot 2) : une ligne par joueur avec une version, pour
/// refuser une modification faite sur une ligne que quelqu'un d'autre a changée. <c>team_roster_state</c> dit si
/// l'effectif est géré ici (une équipe sans joueur peut l'être). Écrit par l'API seule ; RLS sans politique.
/// </summary>
public partial class TeamRoster : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.team_roster (
                id uuid NOT NULL PRIMARY KEY,
                owner_id uuid NOT NULL,
                team_id uuid NOT NULL,
                name text NOT NULL,
                role text NOT NULL,
                position_code text NULL,
                version integer NOT NULL,
                updated_by uuid NOT NULL,
                updated_by_name text NULL,
                updated_at timestamptz NOT NULL,
                CONSTRAINT ck_team_roster_role CHECK (role IN ('Player', 'Organizer', 'Coach', 'President'))
            )
            """);
        migrationBuilder.Sql("CREATE INDEX ix_team_roster_team ON alfariq.team_roster (owner_id, team_id)");
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.team_roster_state (
                owner_id uuid NOT NULL,
                team_id uuid NOT NULL,
                started_at timestamptz NOT NULL,
                CONSTRAINT pk_team_roster_state PRIMARY KEY (owner_id, team_id)
            )
            """);
        foreach (var table in new[] { "team_roster", "team_roster_state" })
        {
            migrationBuilder.Sql($"ALTER TABLE alfariq.{table} ENABLE ROW LEVEL SECURITY");
            migrationBuilder.Sql($$"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                        REVOKE ALL ON alfariq.{{table}} FROM anon;
                    END IF;
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                        REVOKE ALL ON alfariq.{{table}} FROM authenticated;
                    END IF;
                END
                $$
                """);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.team_roster_state");
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.team_roster");
    }
}
