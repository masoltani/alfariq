using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Les liens d'invitation et leurs adhésions (US-026), écrits en SQL et lus par <c>PostgresInvitationStore</c>.
/// Le serveur ne garde que l'empreinte du jeton. Comme les tables de synchronisation, elles ont la sécurité au niveau
/// des lignes (RLS) sans aucune politique : seule l'API y accède.
/// </summary>
public partial class Invitations : Migration
{
    private static readonly string[] Tables = ["invitations", "invitation_members"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.invitations (
                id uuid NOT NULL PRIMARY KEY,
                owner_id uuid NOT NULL,
                token_hash text NOT NULL,
                target text NOT NULL,
                target_id uuid NOT NULL,
                title text NOT NULL,
                starts_at timestamptz NULL,
                location text NULL,
                max_uses integer NOT NULL,
                uses integer NOT NULL DEFAULT 0,
                expires_at timestamptz NOT NULL,
                created_at timestamptz NOT NULL,
                revoked_at timestamptz NULL,
                CONSTRAINT ck_invitations_target CHECK (target IN ('Team', 'Match')),
                CONSTRAINT ck_invitations_places CHECK (max_uses > 0 AND uses >= 0 AND uses <= max_uses)
            )
            """);
        migrationBuilder.Sql(
            "CREATE UNIQUE INDEX ux_invitations_token_hash ON alfariq.invitations (token_hash)");
        migrationBuilder.Sql(
            "CREATE INDEX ix_invitations_owner_target ON alfariq.invitations (owner_id, target, target_id, created_at DESC)");

        // Une ligne par personne et par lien : la clé primaire empêche d'entrer deux fois par le même lien.
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.invitation_members (
                invitation_id uuid NOT NULL REFERENCES alfariq.invitations (id) ON DELETE CASCADE,
                user_id uuid NOT NULL,
                display_name text NOT NULL,
                joined_at timestamptz NOT NULL,
                CONSTRAINT pk_invitation_members PRIMARY KEY (invitation_id, user_id)
            )
            """);
        migrationBuilder.Sql(
            "CREATE INDEX ix_invitation_members_user ON alfariq.invitation_members (user_id, joined_at DESC)");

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
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.invitation_members");
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.invitations");
    }
}
