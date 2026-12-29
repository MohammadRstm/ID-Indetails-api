using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Hybrid employees (approved by the owner on 28 Dec 2026): Design employees who also work on Execution's sites. One
    /// yes/no column on people; everyone starts as no.
    /// </summary>
    public partial class HybridEmployees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_hybrid",
                table: "users",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_hybrid_is_design_employee",
                table: "users",
                sql: "`is_hybrid` = 0 OR (`role_code` = 'employee' AND `domain_code` = 'design')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_users_hybrid_is_design_employee",
                table: "users");

            migrationBuilder.DropColumn(
                name: "is_hybrid",
                table: "users");
        }
    }
}
