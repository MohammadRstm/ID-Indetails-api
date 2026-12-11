using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// The website's enquiries (docs/social-media.md, "Enquiries"): <c>website_enquiries</c> keeps each message the
    /// contact form sends, with the tags of the link its visitor arrived by, and <c>social_enquiries:view</c> lets social
    /// media's admins and the super admins see them. Additive: no existing row changes.
    /// </summary>
    public partial class WebsiteEnquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "website_enquiries",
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
                    message = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    source = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    medium = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    campaign = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    received_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    note = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    handled_by_id = table.Column<long>(type: "bigint", nullable: true),
                    handled_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    client_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_website_enquiries", x => x.id);
                    table.CheckConstraint("ck_website_enquiries_status", "`status` IN ('new', 'contacted', 'became_client', 'not_interested')");
                    table.ForeignKey(
                        name: "fk_website_enquiries_clients_client_id",
                        column: x => x.client_id,
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_website_enquiries_users_handled_by_id",
                        column: x => x.handled_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[] { "social_enquiries:view", "See the messages sent through the website's contact form (enquiries) and mark how each was handled", "social" });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[,]
                {
                    { "social_enquiries:view", "admin" },
                    { "social_enquiries:view", "super_admin" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_website_enquiries_campaign_received_at",
                table: "website_enquiries",
                columns: new[] { "campaign", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_website_enquiries_client_id",
                table: "website_enquiries",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_website_enquiries_handled_by_id",
                table: "website_enquiries",
                column: "handled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_website_enquiries_status_received_at",
                table: "website_enquiries",
                columns: new[] { "status", "received_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "website_enquiries");

            // grants and revokes made to people go before the permission itself
            migrationBuilder.Sql("DELETE FROM `user_permission_overrides` WHERE `permission_code` = 'social_enquiries:view';");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "social_enquiries:view", "admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "social_enquiries:view", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "social_enquiries:view");
        }
    }
}
