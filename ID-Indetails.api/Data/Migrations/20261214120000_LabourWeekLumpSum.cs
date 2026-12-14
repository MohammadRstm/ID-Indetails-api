using ID_Indetails.api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// A week of ground labour can be reported as one sum (docs/execution.md, "Ground labour"): a nullable
    /// <c>lump_sum</c> on <c>labour_weeks</c>. Every existing week stays reported day by day (null).
    /// </summary>
    [DbContext(typeof(IdIndetailsDbContext))]
    [Migration("20261214120000_LabourWeekLumpSum")]
    public partial class LabourWeekLumpSum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "lump_sum",
                table: "labour_weeks",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_labour_weeks_lump_sum_non_negative",
                table: "labour_weeks",
                sql: "`lump_sum` IS NULL OR `lump_sum` >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_labour_weeks_lump_sum_non_negative", table: "labour_weeks");
            migrationBuilder.DropColumn(name: "lump_sum", table: "labour_weeks");
        }
    }
}
