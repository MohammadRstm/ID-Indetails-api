using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Company holidays (2 December 2026): <c>company_holidays</c> (a name) and <c>company_holiday_days</c> (the days it
    /// covers, each day in one holiday at most). Each day is a paid day off for everyone working that day; set by
    /// holders of <c>working_time:manage</c>. No existing data changes: holidays given before as hand excuses stay.
    /// </summary>
    public partial class CompanyHolidays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_holidays",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", Microsoft.EntityFrameworkCore.Metadata.MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    created_by_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_holidays", x => x.id);
                    table.ForeignKey(
                        name: "fk_company_holidays_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "company_holiday_days",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", Microsoft.EntityFrameworkCore.Metadata.MySqlValueGenerationStrategy.IdentityColumn),
                    holiday_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_holiday_days", x => x.id);
                    table.ForeignKey(
                        name: "fk_company_holiday_days_company_holidays_holiday_id",
                        column: x => x.holiday_id,
                        principalTable: "company_holidays",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_company_holiday_days_day",
                table: "company_holiday_days",
                column: "day",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_holiday_days_holiday_id",
                table: "company_holiday_days",
                column: "holiday_id");

            migrationBuilder.CreateIndex(
                name: "ix_company_holidays_created_by_id",
                table: "company_holidays",
                column: "created_by_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_holiday_days");

            migrationBuilder.DropTable(
                name: "company_holidays");
        }
    }
}
