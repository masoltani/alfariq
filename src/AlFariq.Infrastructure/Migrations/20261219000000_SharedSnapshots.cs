using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Les instantanés que les organisateurs publient pour leurs membres (US-067), écrits en SQL et lus par
/// <c>PostgresInvitationStore</c>. Une ligne par organisateur et par équipe (ou match) : republier la remplace.
/// Comme les autres tables, elle a la sécurité au niveau des lignes (RLS) sans politique : seule l'API y accède.
/// </summary>
public partial class SharedSnapshots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.shared_snapshots (
                owner_id uuid NOT NULL,
                target text NOT NULL,
                target_id uuid NOT NULL,
                content text NOT NULL,
                published_at timestamptz NOT NULL,
                CONSTRAINT pk_shared_snapshots PRIMARY KEY (owner_id, target, target_id),
                CONSTRAINT ck_shared_snapshots_target CHECK (target IN ('Team', 'Match')),
                CONSTRAINT ck_shared_snapshots_size CHECK (length(content) <= 262144)
            )
            """);
        migrationBuilder.Sql("ALTER TABLE alfariq.shared_snapshots ENABLE ROW LEVEL SECURITY");
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                    REVOKE ALL ON alfariq.shared_snapshots FROM anon;
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                    REVOKE ALL ON alfariq.shared_snapshots FROM authenticated;
                END IF;
            END
            $$
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.shared_snapshots");
}
