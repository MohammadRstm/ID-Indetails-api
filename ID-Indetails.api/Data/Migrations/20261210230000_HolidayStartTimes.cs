using ID_Indetails.api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Holidays that start at an hour (docs/company.md, "Company holidays"): a nullable start minute on each holiday day.
    /// Every existing day stays the whole day; no row changes.
    /// </summary>
    [DbContext(typeof(IdIndetailsDbContext))]
    [Migration("20261210230000_HolidayStartTimes")]
    public partial class HolidayStartTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "start_minute",
                table: "company_holiday_days",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_company_holiday_days_start_minute",
                table: "company_holiday_days",
                sql: "`start_minute` IS NULL OR (`start_minute` > 0 AND `start_minute` < 1440 AND `start_minute` % 15 = 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_company_holiday_days_start_minute", table: "company_holiday_days");
            migrationBuilder.DropColumn(name: "start_minute", table: "company_holiday_days");
        }
    }
}
