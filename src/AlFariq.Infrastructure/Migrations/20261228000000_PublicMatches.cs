using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// La page publique d'un match (US-030) : une ligne par match, avec l'empreinte du jeton du lien (jamais le jeton) et
/// le contenu publié. Lue sans compte par l'API seule ; RLS sans politique.
/// </summary>
public partial class PublicMatches : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.public_matches (
                owner_id uuid NOT NULL,
                match_id uuid NOT NULL,
                token_hash text NOT NULL,
                content text NOT NULL,
                published_at timestamptz NOT NULL,
                CONSTRAINT pk_public_matches PRIMARY KEY (owner_id, match_id)
            )
            """);
        migrationBuilder.Sql("CREATE UNIQUE INDEX ux_public_matches_token ON alfariq.public_matches (token_hash)");
        migrationBuilder.Sql("ALTER TABLE alfariq.public_matches ENABLE ROW LEVEL SECURITY");
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                    REVOKE ALL ON alfariq.public_matches FROM anon;
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                    REVOKE ALL ON alfariq.public_matches FROM authenticated;
                END IF;
            END
            $$
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.public_matches");
}
