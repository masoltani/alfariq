using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Le journal des modifications d'une équipe ou d'un match partagé (US-070, lot 1) : qui a publié, rejoint, quitté,
/// changé un rôle, créé ou révoqué un lien. Écrit par l'API seule ; sécurité au niveau des lignes sans politique, comme
/// les autres tables. La taille est bornée à l'écriture (200 lignes, 90 jours).
/// </summary>
public partial class TeamJournal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.team_journal (
                id uuid NOT NULL PRIMARY KEY,
                owner_id uuid NOT NULL,
                target text NOT NULL,
                target_id uuid NOT NULL,
                kind text NOT NULL,
                actor_id uuid NOT NULL,
                actor_name text NULL,
                subject_name text NULL,
                value text NULL,
                at timestamptz NOT NULL,
                CONSTRAINT ck_team_journal_target CHECK (target IN ('Team', 'Match'))
            )
            """);
        migrationBuilder.Sql("CREATE INDEX ix_team_journal_scope ON alfariq.team_journal (owner_id, target, target_id, at DESC)");
        migrationBuilder.Sql("ALTER TABLE alfariq.team_journal ENABLE ROW LEVEL SECURITY");
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                    REVOKE ALL ON alfariq.team_journal FROM anon;
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                    REVOKE ALL ON alfariq.team_journal FROM authenticated;
                END IF;
            END
            $$
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.team_journal");
}
