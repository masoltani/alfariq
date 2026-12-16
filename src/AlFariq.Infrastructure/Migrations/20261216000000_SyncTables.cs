using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Tables de la synchronisation (US-022), écrites en SQL : ce sont des documents JSON génériques lus par
/// <c>PostgresSyncStore</c>, sans entités EF Core. La sécurité au niveau des lignes (RLS) est activée sans aucune
/// politique : les rôles publics de Supabase ne voient rien, seule l'API (propriétaire des tables) y accède.
/// </summary>
public partial class SyncTables : Migration
{
    private static readonly string[] Tables = ["sync_records", "sync_cursors", "sync_conflicts"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Une ligne par entité d'un compte. « version » : numéro d'ordre dans le compte, qui sert de curseur.
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.sync_records (
                user_id uuid NOT NULL,
                store text NOT NULL,
                id uuid NOT NULL,
                payload jsonb NOT NULL,
                updated_at timestamptz NOT NULL,
                deleted_at timestamptz NULL,
                version bigint NOT NULL,
                device_id text NOT NULL,
                CONSTRAINT pk_sync_records PRIMARY KEY (user_id, store, id)
            )
            """);
        migrationBuilder.Sql("CREATE INDEX ix_sync_records_user_version ON alfariq.sync_records (user_id, version)");

        // Dernier numéro de version attribué à un compte ; sa ligne sert de verrou à chaque envoi.
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.sync_cursors (
                user_id uuid NOT NULL PRIMARY KEY,
                last_version bigint NOT NULL
            )
            """);

        // Journal des conflits : la version écartée est conservée pour pouvoir la retrouver.
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.sync_conflicts (
                id uuid NOT NULL PRIMARY KEY,
                user_id uuid NOT NULL,
                store text NOT NULL,
                record_id uuid NOT NULL,
                device_id text NOT NULL,
                detected_at timestamptz NOT NULL,
                kept text NOT NULL,
                kept_updated_at timestamptz NOT NULL,
                discarded_updated_at timestamptz NOT NULL,
                discarded_payload jsonb NOT NULL
            )
            """);
        migrationBuilder.Sql(
            "CREATE INDEX ix_sync_conflicts_user_detected ON alfariq.sync_conflicts (user_id, detected_at)");

        foreach (var table in Tables)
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
        foreach (var table in Tables)
        {
            migrationBuilder.Sql($"DROP TABLE IF EXISTS alfariq.{table}");
        }
    }
}
