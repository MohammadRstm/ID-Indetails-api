using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Hourline from Claude and ChatGPT (approved by the owner on 29 Dec 2026): a connected app is a sign-in of its own kind,
    /// so the refresh tokens' check allows the two apps, and connecting one needs the permission connector:use, held by
    /// super admins. No table and no column change.
    /// </summary>
    public partial class Connector : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_refresh_tokens_client",
                table: "refresh_tokens");

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[] { "connector:use", "Connect Claude or ChatGPT to Hourline, to read and change from there what they may read and change here", null });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[] { "connector:use", "super_admin" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_refresh_tokens_client",
                table: "refresh_tokens",
                sql: "`client` IN ('web', 'mobile', 'installed', 'claude', 'chat_gpt')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // the apps' connections go: the values their rows hold aren't allowed before this migration
            migrationBuilder.Sql("UPDATE `refresh_tokens` SET `replaced_by_id` = NULL WHERE `client` IN ('claude', 'chat_gpt');");
            migrationBuilder.Sql("DELETE FROM `refresh_tokens` WHERE `client` IN ('claude', 'chat_gpt');");

            // grants and revokes made to people go before the permission itself
            migrationBuilder.Sql("DELETE FROM `user_permission_overrides` WHERE `permission_code` = 'connector:use';");

            migrationBuilder.DropCheckConstraint(
                name: "ck_refresh_tokens_client",
                table: "refresh_tokens");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "connector:use", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "connector:use");

            migrationBuilder.AddCheckConstraint(
                name: "ck_refresh_tokens_client",
                table: "refresh_tokens",
                sql: "`client` IN ('web', 'mobile', 'installed')");
        }
    }
}
