using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// Les notifications de chaque personne (US-031), écrites en SQL et lues par <c>PostgresNotificationStore</c>. Le
/// texte n'est pas gardé : seulement le type et ce qu'il faut pour le composer dans la langue de la personne. Sécurité
/// au niveau des lignes (RLS) sans politique, comme les autres tables : seule l'API y accède.
/// </summary>
public partial class Notifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE alfariq.notifications (
                id uuid NOT NULL,
                user_id uuid NOT NULL,
                type text NOT NULL,
                target text NOT NULL,
                target_id uuid NOT NULL,
                invitation_id uuid NULL,
                title text NOT NULL,
                actor text NULL,
                response text NULL,
                created_at timestamptz NOT NULL,
                read_at timestamptz NULL,
                CONSTRAINT pk_notifications PRIMARY KEY (id),
                CONSTRAINT ck_notifications_type CHECK (type IN
                    ('MemberJoined', 'RsvpAnswered', 'Promoted', 'MaybeRemoved', 'MatchChanged', 'MatchCancelled')),
                CONSTRAINT ck_notifications_target CHECK (target IN ('Team', 'Match'))
            )
            """);
        migrationBuilder.Sql(
            "CREATE INDEX ix_notifications_user_created ON alfariq.notifications (user_id, created_at DESC)");
        migrationBuilder.Sql("ALTER TABLE alfariq.notifications ENABLE ROW LEVEL SECURITY");
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                    REVOKE ALL ON alfariq.notifications FROM anon;
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                    REVOKE ALL ON alfariq.notifications FROM authenticated;
                END IF;
            END
            $$
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE IF EXISTS alfariq.notifications");
}
