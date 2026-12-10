using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectTypesAndClientReach : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "area_m2",
                table: "projects",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "project_type_id",
                table: "projects",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "country_code",
                table: "clients",
                type: "char(2)",
                fixedLength: true,
                maxLength: 2,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "clients",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "project_types",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    position = table.Column<int>(type: "int", nullable: false),
                    archived_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_types", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "project_types",
                columns: new[] { "id", "archived_at", "created_at", "name", "position" },
                values: new object[,]
                {
                    { 1L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Villa", 1 },
                    { 2L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Apartment building", 2 },
                    { 3L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Apartment", 3 },
                    { 4L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Commercial", 4 },
                    { 5L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Hospitality", 5 },
                    { 6L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Interior", 6 },
                    { 7L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Landscape", 7 },
                    { 8L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Renovation", 8 },
                    { 9L, null, new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "Other", 9 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_projects_project_type_id",
                table: "projects",
                column: "project_type_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_clients_source",
                table: "clients",
                sql: "`source` IN ('referral', 'instagram', 'facebook', 'website', 'lead_ad', 'walk_in', 'other')");

            migrationBuilder.CreateIndex(
                name: "ix_project_types_name",
                table: "project_types",
                column: "name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_projects_project_types_project_type_id",
                table: "projects",
                column: "project_type_id",
                principalTable: "project_types",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_projects_project_types_project_type_id",
                table: "projects");

            migrationBuilder.DropTable(
                name: "project_types");

            migrationBuilder.DropIndex(
                name: "ix_projects_project_type_id",
                table: "projects");

            migrationBuilder.DropCheckConstraint(
                name: "ck_clients_source",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "area_m2",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "project_type_id",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "country_code",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "source",
                table: "clients");
        }
    }
}
