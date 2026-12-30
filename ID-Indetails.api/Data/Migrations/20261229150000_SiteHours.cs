using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Hours on Execution sites (approved by the owner on 28 Dec 2026): the site's work item each piece of work was on and
    /// how far along it was after it, both empty on Design projects and on every entry logged before, and the permission
    /// site_hours:view, held by admins (Execution's, as it is limited to that business) and super admins.
    /// </summary>
    public partial class SiteHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "progress_pct",
                table: "work_entries",
                type: "tinyint unsigned",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "work_item_id",
                table: "work_entries",
                type: "bigint",
                nullable: true);

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[] { "site_hours:view", "See who logged hours on Execution sites, and how many", "execution" });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[,]
                {
                    { "site_hours:view", "admin" },
                    { "site_hours:view", "super_admin" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_entries_work_item_id",
                table: "work_entries",
                column: "work_item_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_work_entries_work_item_progress",
                table: "work_entries",
                sql: "(`work_item_id` IS NULL AND `progress_pct` IS NULL) OR (`work_item_id` IS NOT NULL AND `progress_pct` IS NOT NULL AND `progress_pct` <= 100)");

            migrationBuilder.AddForeignKey(
                name: "fk_work_entries_project_work_items_work_item_id",
                table: "work_entries",
                column: "work_item_id",
                principalTable: "project_work_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_work_entries_project_work_items_work_item_id",
                table: "work_entries");

            migrationBuilder.DropIndex(
                name: "ix_work_entries_work_item_id",
                table: "work_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_work_entries_work_item_progress",
                table: "work_entries");

            // grants and revokes made to people go before the permission itself
            migrationBuilder.Sql("DELETE FROM `user_permission_overrides` WHERE `permission_code` = 'site_hours:view';");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "site_hours:view", "admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "site_hours:view", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "site_hours:view");

            migrationBuilder.DropColumn(
                name: "progress_pct",
                table: "work_entries");

            migrationBuilder.DropColumn(
                name: "work_item_id",
                table: "work_entries");
        }
    }
}
