using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class TalentJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "applicants",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    email = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    phone = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    city = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    country = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applicants", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "job_positions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    slug = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    title = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    city = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    country = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    workplace = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    contract_type = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    description = table.Column<string>(type: "text", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    pay_min = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    pay_max = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    pay_currency = table.Column<string>(type: "char(3)", fixedLength: true, maxLength: 3, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    pay_shown = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    portfolio = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    closes_on = table.Column<DateOnly>(type: "date", nullable: true),
                    opened_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    closed_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    owner_id = table.Column<long>(type: "bigint", nullable: true),
                    revision = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    created_by_id = table.Column<long>(type: "bigint", nullable: true),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    updated_by_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_positions", x => x.id);
                    table.CheckConstraint("ck_job_positions_contract_type", "`contract_type` IN ('full_time', 'part_time', 'contract', 'internship')");
                    table.CheckConstraint("ck_job_positions_pay", "(`pay_min` IS NULL AND `pay_max` IS NULL AND `pay_currency` IS NULL) OR (`pay_currency` IS NOT NULL AND (`pay_min` IS NOT NULL OR `pay_max` IS NOT NULL))");
                    table.CheckConstraint("ck_job_positions_pay_range", "`pay_min` IS NULL OR `pay_max` IS NULL OR `pay_max` >= `pay_min`");
                    table.CheckConstraint("ck_job_positions_portfolio", "`portfolio` IN ('not_asked', 'optional', 'required')");
                    table.CheckConstraint("ck_job_positions_status", "`status` IN ('draft', 'open', 'closed')");
                    table.CheckConstraint("ck_job_positions_workplace", "`workplace` IN ('on_site', 'hybrid', 'remote')");
                    table.ForeignKey(
                        name: "fk_job_positions_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_job_positions_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_job_positions_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "job_applications",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    applicant_id = table.Column<long>(type: "bigint", nullable: false),
                    job_position_id = table.Column<long>(type: "bigint", nullable: true),
                    cv_key = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cv_name = table.Column<string>(type: "varchar(110)", maxLength: 110, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cv_type = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cv_size = table.Column<long>(type: "bigint", nullable: false),
                    earliest_start = table.Column<DateOnly>(type: "date", nullable: true),
                    expected_pay = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    expected_pay_currency = table.Column<string>(type: "char(3)", fixedLength: true, maxLength: 3, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    right_to_work = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    portfolio_url = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    heard_from = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    source = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    consent_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    privacy_notice_version = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    keep_for_future = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    note = table.Column<string>(type: "text", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    not_selected_emailed_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    submitted_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    added_by_id = table.Column<long>(type: "bigint", nullable: true),
                    status_changed_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    status_changed_by_id = table.Column<long>(type: "bigint", nullable: true),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    updated_by_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_applications", x => x.id);
                    table.CheckConstraint("ck_job_applications_expected_pay", "(`expected_pay` IS NULL) = (`expected_pay_currency` IS NULL)");
                    table.CheckConstraint("ck_job_applications_right_to_work", "`right_to_work` IN ('yes', 'needs_visa')");
                    table.CheckConstraint("ck_job_applications_status", "`status` IN ('new', 'shortlisted', 'interview', 'offer', 'hired', 'not_selected', 'withdrew')");
                    table.ForeignKey(
                        name: "fk_job_applications_applicants_applicant_id",
                        column: x => x.applicant_id,
                        principalTable: "applicants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_job_applications_job_positions_job_position_id",
                        column: x => x.job_position_id,
                        principalTable: "job_positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_job_applications_users_added_by_id",
                        column: x => x.added_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_job_applications_users_status_changed_by_id",
                        column: x => x.status_changed_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_job_applications_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "job_requirements",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    job_position_id = table.Column<long>(type: "bigint", nullable: false),
                    text = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    must_have = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_requirements", x => x.id);
                    table.ForeignKey(
                        name: "fk_job_requirements_job_positions_job_position_id",
                        column: x => x.job_position_id,
                        principalTable: "job_positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "domains",
                columns: new[] { "code", "name" },
                values: new object[] { "talent", "Talent" });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[,]
                {
                    { "talent:manage", "Post and close job openings, and move applicants through hiring", "talent" },
                    { "talent:view", "View the company's job openings, the people who applied and their CVs", "talent" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[,]
                {
                    { "talent:manage", "admin" },
                    { "talent:view", "admin" },
                    { "talent:manage", "super_admin" },
                    { "talent:view", "super_admin" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_applicants_email",
                table: "applicants",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_added_by_id",
                table: "job_applications",
                column: "added_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_applicant_id_job_position_id",
                table: "job_applications",
                columns: new[] { "applicant_id", "job_position_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_cv_key",
                table: "job_applications",
                column: "cv_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_job_position_id_status",
                table: "job_applications",
                columns: new[] { "job_position_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_status_changed_by_id",
                table: "job_applications",
                column: "status_changed_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_applications_updated_by_id",
                table: "job_applications",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_positions_created_by_id",
                table: "job_positions",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_positions_owner_id",
                table: "job_positions",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_positions_slug",
                table: "job_positions",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_job_positions_status",
                table: "job_positions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_job_positions_updated_by_id",
                table: "job_positions",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_requirements_job_position_id_position",
                table: "job_requirements",
                columns: new[] { "job_position_id", "position" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_applications");

            migrationBuilder.DropTable(
                name: "job_requirements");

            migrationBuilder.DropTable(
                name: "applicants");

            migrationBuilder.DropTable(
                name: "job_positions");

            // grants and revokes made to people go before the permissions themselves
            migrationBuilder.Sql(
                "DELETE FROM `user_permission_overrides` WHERE `permission_code` IN ('talent:view', 'talent:manage');");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "talent:manage", "admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "talent:view", "admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "talent:manage", "super_admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "talent:view", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "talent:manage");

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "talent:view");

            migrationBuilder.DeleteData(
                table: "domains",
                keyColumn: "code",
                keyValue: "talent");
        }
    }
}
