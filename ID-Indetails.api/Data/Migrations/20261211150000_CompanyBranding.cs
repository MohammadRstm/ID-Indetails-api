using ID_Indetails.api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// The company's look as settings (docs/company.md, "Branding"): a theme, the orb's colours, a sign-in picture and a
    /// mark behind the home page. The existing row takes the app's own look ('default', 'colour', no pictures), so
    /// nothing changes until someone sets them.
    /// </summary>
    [DbContext(typeof(IdIndetailsDbContext))]
    [Migration("20261211150000_CompanyBranding")]
    public partial class CompanyBranding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "brand_theme",
                table: "company_settings",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "default")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "orb_style",
                table: "company_settings",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "colour")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "sign_in_picture_file_id",
                table: "company_settings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "background_mark_file_id",
                table: "company_settings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_company_settings_brand_theme",
                table: "company_settings",
                sql: "`brand_theme` IN ('default', 'monochrome')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_company_settings_orb_style",
                table: "company_settings",
                sql: "`orb_style` IN ('colour', 'greyscale')");

            migrationBuilder.CreateIndex(
                name: "ix_company_settings_sign_in_picture_file_id",
                table: "company_settings",
                column: "sign_in_picture_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_company_settings_background_mark_file_id",
                table: "company_settings",
                column: "background_mark_file_id");

            migrationBuilder.AddForeignKey(
                name: "fk_company_settings_files_sign_in_picture_file_id",
                table: "company_settings",
                column: "sign_in_picture_file_id",
                principalTable: "files",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_company_settings_files_background_mark_file_id",
                table: "company_settings",
                column: "background_mark_file_id",
                principalTable: "files",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "fk_company_settings_files_background_mark_file_id", table: "company_settings");
            migrationBuilder.DropForeignKey(name: "fk_company_settings_files_sign_in_picture_file_id", table: "company_settings");
            migrationBuilder.DropIndex(name: "ix_company_settings_background_mark_file_id", table: "company_settings");
            migrationBuilder.DropIndex(name: "ix_company_settings_sign_in_picture_file_id", table: "company_settings");
            migrationBuilder.DropCheckConstraint(name: "ck_company_settings_orb_style", table: "company_settings");
            migrationBuilder.DropCheckConstraint(name: "ck_company_settings_brand_theme", table: "company_settings");
            migrationBuilder.DropColumn(name: "background_mark_file_id", table: "company_settings");
            migrationBuilder.DropColumn(name: "sign_in_picture_file_id", table: "company_settings");
            migrationBuilder.DropColumn(name: "orb_style", table: "company_settings");
            migrationBuilder.DropColumn(name: "brand_theme", table: "company_settings");
        }
    }
}
