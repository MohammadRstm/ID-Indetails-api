using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Execution sites' progress by work type (approved by the owner on 28 Dec 2026): the list of work types with its nine
    /// first ones, each site's items with their dates and weights, what was said of them, and the permission
    /// site_progress:manage, held by admins (Execution's, as it is limited to that business) and super admins. No existing
    /// row changes: a site keeps the progress it has until its items are set.
    /// </summary>
    public partial class SiteWorkTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_types",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    position = table.Column<int>(type: "int", nullable: false),
                    archived_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_types", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "project_work_items",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    project_id = table.Column<long>(type: "bigint", nullable: false),
                    work_type_id = table.Column<long>(type: "bigint", nullable: false),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: true),
                    deadline = table.Column<DateOnly>(type: "date", nullable: false),
                    weight = table.Column<decimal>(type: "decimal(5,4)", precision: 5, scale: 4, nullable: false),
                    progress_pct = table.Column<byte>(type: "tinyint unsigned", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    created_by_id = table.Column<long>(type: "bigint", nullable: false),
                    removed_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_work_items", x => x.id);
                    table.CheckConstraint("ck_project_work_items_dates", "`starts_on` IS NULL OR `starts_on` <= `deadline`");
                    table.CheckConstraint("ck_project_work_items_progress_pct", "`progress_pct` <= 100");
                    table.CheckConstraint("ck_project_work_items_weight", "`weight` > 0 AND `weight` <= 1");
                    table.ForeignKey(
                        name: "fk_project_work_items_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_work_items_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_work_items_work_types_work_type_id",
                        column: x => x.work_type_id,
                        principalTable: "work_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "project_work_item_changes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    work_item_id = table.Column<long>(type: "bigint", nullable: false),
                    progress_pct = table.Column<byte>(type: "tinyint unsigned", nullable: false),
                    reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    changed_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    changed_by_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_work_item_changes", x => x.id);
                    table.CheckConstraint("ck_project_work_item_changes_progress_pct", "`progress_pct` <= 100");
                    table.ForeignKey(
                        name: "fk_project_work_item_changes_project_work_items_work_item_id",
                        column: x => x.work_item_id,
                        principalTable: "project_work_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_work_item_changes_users_changed_by_id",
                        column: x => x.changed_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "work_types",
                columns: new[] { "id", "archived_at", "created_at", "name", "position" },
                values: new object[,]
                {
                    { 1L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "HVAC", 1 },
                    { 2L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Sanitary", 2 },
                    { 3L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Electrical work", 3 },
                    { 4L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Flooring tile", 4 },
                    { 5L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Ceiling work", 5 },
                    { 6L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Paint", 6 },
                    { 7L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Wood work", 7 },
                    { 8L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Glass and doors", 8 },
                    { 9L, null, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Utc), "Furniture", 9 }
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[] { "site_progress:manage", "Set sites' work types, their dates and weights, and correct how far along they are", "execution" });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[,]
                {
                    { "site_progress:manage", "admin" },
                    { "site_progress:manage", "super_admin" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_types_name",
                table: "work_types",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_work_items_created_by_id",
                table: "project_work_items",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_work_items_project_id_work_type_id",
                table: "project_work_items",
                columns: new[] { "project_id", "work_type_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_work_items_work_type_id",
                table: "project_work_items",
                column: "work_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_work_item_changes_changed_by_id",
                table: "project_work_item_changes",
                column: "changed_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_work_item_changes_work_item_id_changed_at",
                table: "project_work_item_changes",
                columns: new[] { "work_item_id", "changed_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_work_item_changes");

            migrationBuilder.DropTable(
                name: "project_work_items");

            migrationBuilder.DropTable(
                name: "work_types");

            // grants and revokes made to people go before the permission itself
            migrationBuilder.Sql("DELETE FROM `user_permission_overrides` WHERE `permission_code` = 'site_progress:manage';");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "site_progress:manage", "admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "site_progress:manage", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "site_progress:manage");
        }
    }
}
