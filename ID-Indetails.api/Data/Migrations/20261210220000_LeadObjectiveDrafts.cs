using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LeadObjectiveDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_lead_search_runs_kind",
                table: "lead_search_runs");

            migrationBuilder.AddColumn<string>(
                name: "language",
                table: "lead_search_runs",
                type: "varchar(8)",
                maxLength: 8,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "market",
                table: "lead_search_runs",
                type: "char(2)",
                fixedLength: true,
                maxLength: 2,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "drafted_by_run_id",
                table: "lead_objectives",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_lead_search_runs_kind",
                table: "lead_search_runs",
                sql: "`kind` IN ('search', 'deeper_look', 'objective_draft')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lead_search_runs_pair_with_draft",
                table: "lead_search_runs",
                sql: "(`market` IS NULL) = (`language` IS NULL) AND (`market` IS NULL OR `kind` = 'objective_draft')");

            migrationBuilder.CreateIndex(
                name: "ix_lead_objectives_drafted_by_run_id",
                table: "lead_objectives",
                column: "drafted_by_run_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lead_objectives_draft_off",
                table: "lead_objectives",
                sql: "`drafted_by_run_id` IS NULL OR NOT `active`");

            migrationBuilder.AddForeignKey(
                name: "fk_lead_objectives_lead_search_runs_drafted_by_run_id",
                table: "lead_objectives",
                column: "drafted_by_run_id",
                principalTable: "lead_search_runs",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_lead_objectives_lead_search_runs_drafted_by_run_id",
                table: "lead_objectives");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lead_search_runs_kind",
                table: "lead_search_runs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lead_search_runs_pair_with_draft",
                table: "lead_search_runs");

            migrationBuilder.DropIndex(
                name: "ix_lead_objectives_drafted_by_run_id",
                table: "lead_objectives");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lead_objectives_draft_off",
                table: "lead_objectives");

            migrationBuilder.DropColumn(
                name: "language",
                table: "lead_search_runs");

            migrationBuilder.DropColumn(
                name: "market",
                table: "lead_search_runs");

            migrationBuilder.DropColumn(
                name: "drafted_by_run_id",
                table: "lead_objectives");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lead_search_runs_kind",
                table: "lead_search_runs",
                sql: "`kind` IN ('search', 'deeper_look')");
        }
    }
}
