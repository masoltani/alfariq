using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Les réponses des invités à un match (US-027), écrites en SQL et lues par <c>PostgresInvitationStore</c>. Une ligne
/// par organisateur, match et invité : la clé primaire empêche une seconde réponse. Sécurité au niveau des lignes
/// (RLS) sans politique, comme les autres tables : seule l'API y accède.
/// </summary>
public partial class Rsvp : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.rsvp_responses (
                owner_id uuid NOT NULL,
                target_id uuid NOT NULL,
                user_id uuid NOT NULL,
                response text NOT NULL,
                answered_at timestamptz NOT NULL,
                CONSTRAINT pk_rsvp_responses PRIMARY KEY (owner_id, target_id, user_id),
                CONSTRAINT ck_rsvp_responses_response CHECK (response IN ('Yes', 'Maybe', 'No', 'Withdrawn', 'Removed'))
            )
            """);
        migrationBuilder.Sql("ALTER TABLE alfariq.rsvp_responses ENABLE ROW LEVEL SECURITY");
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                    REVOKE ALL ON alfariq.rsvp_responses FROM anon;
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                    REVOKE ALL ON alfariq.rsvp_responses FROM authenticated;
                END IF;
            END
            $$
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.rsvp_responses");
}
