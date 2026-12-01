using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// The paid break stays in December 2026 (1 December 2026): the <c>OvertimeThreshold</c> migration put in a company
    /// week with no break from 1 December 2026, which the owner reversed on 19 November (the break stays 60 minutes).
    /// Production had that row deleted then; this deletes it wherever it is left (development and new databases), so
    /// every database keeps the 60-minute break. Only the seeded row goes: one a person set (created_by_id) stays.
    /// </summary>
    public partial class BreakStaysInDecember : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM `working_time_policies` WHERE `effective_from` = '2026-12-01' AND `break_minutes` = 0 AND `created_by_id` IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // the week without a break was a decision taken back: going down doesn't put it in again
        }
    }
}
