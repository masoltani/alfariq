using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Le calendrier partagé d'une équipe, géré sur le serveur (US-070, lot 3) : une ligne par match avec une version, pour
/// refuser une modification faite sur une ligne que quelqu'un d'autre a changée. <c>team_fixtures_state</c> dit si le
/// calendrier est géré ici. Écrit par l'API seule ; RLS sans politique.
/// </summary>
public partial class TeamFixtures : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.team_fixtures (
                id uuid NOT NULL PRIMARY KEY,
                owner_id uuid NOT NULL,
                team_id uuid NOT NULL,
                starts_at timestamptz NOT NULL,
                location text NULL,
                players_per_side integer NOT NULL,
                version integer NOT NULL,
                updated_by uuid NOT NULL,
                updated_by_name text NULL,
                updated_at timestamptz NOT NULL
            )
            """);
        migrationBuilder.Sql("CREATE INDEX ix_team_fixtures_team ON alfariq.team_fixtures (owner_id, team_id, starts_at)");
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.team_fixtures_state (
                owner_id uuid NOT NULL,
                team_id uuid NOT NULL,
                started_at timestamptz NOT NULL,
                CONSTRAINT pk_team_fixtures_state PRIMARY KEY (owner_id, team_id)
            )
            """);
        foreach (var table in new[] { "team_fixtures", "team_fixtures_state" })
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
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.team_fixtures_state");
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.team_fixtures");
    }
}
