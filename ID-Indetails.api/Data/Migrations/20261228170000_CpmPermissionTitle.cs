using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>The title of boa:manage says CPM, the record's right name; the code and the grants stay.</summary>
    public partial class CpmPermissionTitle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "boa:manage",
                column: "description",
                value: "Keep Design projects' CPM (Construction Progress Monitoring): what the client asked for, what was issued, meetings and comments, and download it");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "boa:manage",
                column: "description",
                value: "Keep Design projects' BOA: what the client asked for, what was issued, meetings and comments, and download it");
        }
    }
}
