using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Refused hours: what a super admin refused of the time people logged (work_entry_refusals, each on the soft-deleted
    /// work entry that holds the refused stretch), and the permission work_entry:refuse, super admins' by default.
    /// </summary>
    public partial class WorkEntryRefusals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_entry_refusals",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    work_entry_id = table.Column<long>(type: "bigint", nullable: false),
                    log_started_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    log_ended_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    refused_by_id = table.Column<long>(type: "bigint", nullable: false),
                    refused_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    relog_opened_by_id = table.Column<long>(type: "bigint", nullable: true),
                    relog_opened_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    undone_by_id = table.Column<long>(type: "bigint", nullable: true),
                    undone_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_entry_refusals", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_entry_refusals_users_refused_by_id",
                        column: x => x.refused_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_entry_refusals_users_relog_opened_by_id",
                        column: x => x.relog_opened_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_entry_refusals_users_undone_by_id",
                        column: x => x.undone_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_entry_refusals_work_entries_work_entry_id",
                        column: x => x.work_entry_id,
                        principalTable: "work_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[] { "work_entry:refuse", "Refuse hours people logged, undo it, or let them log the time again", "design" });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[] { "work_entry:refuse", "super_admin" });

            migrationBuilder.CreateIndex(
                name: "ix_work_entry_refusals_refused_by_id",
                table: "work_entry_refusals",
                column: "refused_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_entry_refusals_relog_opened_by_id",
                table: "work_entry_refusals",
                column: "relog_opened_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_entry_refusals_undone_by_id",
                table: "work_entry_refusals",
                column: "undone_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_entry_refusals_work_entry_id",
                table: "work_entry_refusals",
                column: "work_entry_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // the refused hours stay deleted entries; only the record of who refused them goes
            migrationBuilder.DropTable(
                name: "work_entry_refusals");

            // grants and revokes made to people go before the permission itself
            migrationBuilder.Sql("DELETE FROM `user_permission_overrides` WHERE `permission_code` = 'work_entry:refuse';");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "work_entry:refuse", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "work_entry:refuse");
        }
    }
}
