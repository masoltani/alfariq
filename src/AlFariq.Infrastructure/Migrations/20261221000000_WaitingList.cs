using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlFariq.Infrastructure.Migrations;

/// <summary>
/// La liste d'attente d'un match (US-029) : la contrainte de la table des réponses accepte la réponse « Waiting ». Le
/// rang n'est pas gardé : il se déduit de l'heure de réponse, ce qui évite de renuméroter quand quelqu'un se retire.
/// </summary>
public partial class WaitingList : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE alfariq.rsvp_responses DROP CONSTRAINT ck_rsvp_responses_response");
        migrationBuilder.Sql("""
            ALTER TABLE alfariq.rsvp_responses ADD CONSTRAINT ck_rsvp_responses_response
                CHECK (response IN ('Yes', 'Maybe', 'No', 'Withdrawn', 'Removed', 'Waiting'))
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Les personnes en attente redeviennent « retirées » : l'ancienne contrainte ne connaît pas l'attente.
        migrationBuilder.Sql("UPDATE alfariq.rsvp_responses SET response = 'Removed' WHERE response = 'Waiting'");
        migrationBuilder.Sql("ALTER TABLE alfariq.rsvp_responses DROP CONSTRAINT ck_rsvp_responses_response");
        migrationBuilder.Sql("""
            ALTER TABLE alfariq.rsvp_responses ADD CONSTRAINT ck_rsvp_responses_response
                CHECK (response IN ('Yes', 'Maybe', 'No', 'Withdrawn', 'Removed'))
            """);
    }
}
