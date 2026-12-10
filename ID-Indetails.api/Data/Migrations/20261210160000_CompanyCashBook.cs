using System;
using ID_Indetails.api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// The company's cash book (docs/company.md, "Cash book"): a year's opening balance set by hand, and money put in or
    /// taken out by hand. Two new tables; no existing row changes.
    /// </summary>
    [DbContext(typeof(IdIndetailsDbContext))]
    [Migration("20261210160000_CompanyCashBook")]
    public partial class CompanyCashBook : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_cash_adjustments",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_by_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_cash_adjustments", x => x.id);
                    table.CheckConstraint("ck_company_cash_adjustments_amount_not_zero", "`amount` <> 0");
                    table.ForeignKey(
                        name: "fk_company_cash_adjustments_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "company_cash_openings",
                columns: table => new
                {
                    year = table.Column<int>(type: "int", nullable: false),
                    amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    set_by_id = table.Column<long>(type: "bigint", nullable: false),
                    set_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_cash_openings", x => x.year);
                    table.ForeignKey(
                        name: "fk_company_cash_openings_users_set_by_id",
                        column: x => x.set_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_company_cash_adjustments_created_by_id",
                table: "company_cash_adjustments",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_company_cash_adjustments_day",
                table: "company_cash_adjustments",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "ix_company_cash_openings_set_by_id",
                table: "company_cash_openings",
                column: "set_by_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "company_cash_adjustments");
            migrationBuilder.DropTable(name: "company_cash_openings");
        }
    }
}
