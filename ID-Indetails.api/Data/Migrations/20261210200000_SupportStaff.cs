using ID_Indetails.api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Support staff (docs/employees.md, "Support staff"): the role <c>staff</c>, people paid a fixed salary with no
    /// account. They belong to no business and are active without a password; they never have one. No existing row changes.
    /// </summary>
    [DbContext(typeof(IdIndetailsDbContext))]
    [Migration("20261210200000_SupportStaff")]
    public partial class SupportStaff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "code", "name", "rank" },
                columnTypes: new[] { "varchar(32)", "varchar(64)", "tinyint unsigned" },
                values: new object[] { "staff", "Support staff", (byte)0 });

            migrationBuilder.DropCheckConstraint(name: "ck_users_active_has_credentials", table: "users");
            migrationBuilder.DropCheckConstraint(name: "ck_users_super_admin_has_no_domain", table: "users");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_active_has_credentials",
                table: "users",
                sql: "`status` <> 'active' OR ((`password_hash` IS NOT NULL OR `role_code` = 'staff') AND `first_name` IS NOT NULL AND `last_name` IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_staff_has_no_password",
                table: "users",
                sql: "`role_code` <> 'staff' OR `password_hash` IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_super_admin_has_no_domain",
                table: "users",
                sql: "(`role_code` IN ('super_admin', 'staff')) = (`domain_code` IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_users_active_has_credentials", table: "users");
            migrationBuilder.DropCheckConstraint(name: "ck_users_staff_has_no_password", table: "users");
            migrationBuilder.DropCheckConstraint(name: "ck_users_super_admin_has_no_domain", table: "users");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_active_has_credentials",
                table: "users",
                sql: "`status` <> 'active' OR (`password_hash` IS NOT NULL AND `first_name` IS NOT NULL AND `last_name` IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_super_admin_has_no_domain",
                table: "users",
                sql: "(`role_code` = 'super_admin') = (`domain_code` IS NULL)");

            migrationBuilder.DeleteData(table: "roles", keyColumn: "code", keyColumnType: "varchar(32)", keyValue: "staff");
        }
    }
}
