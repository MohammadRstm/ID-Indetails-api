using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SocialPlanRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "social_plan_runs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    started_by_id = table.Column<long>(type: "bigint", nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cost_usd = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    started_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    finished_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_plan_runs", x => x.id);
                    table.CheckConstraint("ck_social_plan_runs_period", "`date_to` >= `date_from`");
                    table.CheckConstraint("ck_social_plan_runs_status", "`status` IN ('queued', 'running', 'done', 'failed', 'stopped')");
                    table.ForeignKey(
                        name: "fk_social_plan_runs_users_started_by_id",
                        column: x => x.started_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_plan_run_campaigns",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    run_id = table.Column<long>(type: "bigint", nullable: false),
                    campaign_id = table.Column<long>(type: "bigint", nullable: false),
                    position = table.Column<int>(type: "int", nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    posts_scheduled = table.Column<int>(type: "int", nullable: false),
                    cost_usd = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    error = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    summary = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    started_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    finished_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_plan_run_campaigns", x => x.id);
                    table.CheckConstraint("ck_social_plan_run_campaigns_posts_non_negative", "`posts_scheduled` >= 0");
                    table.CheckConstraint("ck_social_plan_run_campaigns_status", "`status` IN ('queued', 'running', 'done', 'failed', 'skipped')");
                    table.ForeignKey(
                        name: "fk_social_plan_run_campaigns_social_campaigns_campaign_id",
                        column: x => x.campaign_id,
                        principalTable: "social_campaigns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_plan_run_campaigns_social_plan_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "social_plan_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_social_plan_run_campaigns_campaign_id",
                table: "social_plan_run_campaigns",
                column: "campaign_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_plan_run_campaigns_finished_at",
                table: "social_plan_run_campaigns",
                column: "finished_at");

            migrationBuilder.CreateIndex(
                name: "ix_social_plan_run_campaigns_run_id_position",
                table: "social_plan_run_campaigns",
                columns: new[] { "run_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_plan_runs_started_by_id",
                table: "social_plan_runs",
                column: "started_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_plan_runs_status_created_at",
                table: "social_plan_runs",
                columns: new[] { "status", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_plan_run_campaigns");

            migrationBuilder.DropTable(
                name: "social_plan_runs");
        }
    }
}
