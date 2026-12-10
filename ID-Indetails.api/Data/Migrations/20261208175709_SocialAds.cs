using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// The company's Meta ads (docs/social-media.md, "Ads"): the ad campaigns read from or boosted through Hourline
    /// (<c>social_ad_campaigns</c>), what each spent and brought a day (<c>social_ad_metrics</c>, a company expense), the
    /// people who filled in its forms (<c>social_leads</c>), the two spending caps on <c>social_settings</c>, and the
    /// permissions <c>social_ads:manage</c> and <c>social_leads:view</c>, for super admins only. Additive: no existing
    /// row changes.
    /// </summary>
    public partial class SocialAds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ad_cap_per_boost",
                table: "social_settings",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ad_cap_per_month",
                table: "social_settings",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "social_ad_campaigns",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    external_id = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ad_set_external_id = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ad_external_id = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    goal = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    meta_status = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    step = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    currency = table.Column<string>(type: "char(3)", fixedLength: true, maxLength: 3, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    daily_budget = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    total_budget = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    starts_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    ends_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    audience = table.Column<string>(type: "text", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    housing = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    target_id = table.Column<long>(type: "bigint", nullable: true),
                    chat = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    lead_form_id = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    lead_form_name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    from_hourline = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_by_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    read_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    error_message = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_ad_campaigns", x => x.id);
                    table.CheckConstraint("ck_social_ad_campaigns_chat", "`chat` IN ('messenger', 'instagram_direct')");
                    table.CheckConstraint("ck_social_ad_campaigns_goal", "`goal` IN ('seen', 'messages', 'leads', 'other')");
                    table.CheckConstraint("ck_social_ad_campaigns_status", "`status` IN ('setting_up', 'in_review', 'active', 'paused', 'finished', 'stopped', 'rejected', 'failed')");
                    table.CheckConstraint("ck_social_ad_campaigns_step", "`step` IN ('none', 'campaign', 'ad_set', 'ad', 'live')");
                    table.ForeignKey(
                        name: "fk_social_ad_campaigns_social_post_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "social_post_targets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_ad_campaigns_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_ad_metrics",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    campaign_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    spend = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    reach = table.Column<long>(type: "bigint", nullable: true),
                    impressions = table.Column<long>(type: "bigint", nullable: true),
                    clicks = table.Column<long>(type: "bigint", nullable: true),
                    messages = table.Column<long>(type: "bigint", nullable: true),
                    leads = table.Column<long>(type: "bigint", nullable: true),
                    fetched_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_ad_metrics", x => x.id);
                    table.ForeignKey(
                        name: "fk_social_ad_metrics_social_ad_campaigns_campaign_id",
                        column: x => x.campaign_id,
                        principalTable: "social_ad_campaigns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_leads",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    external_id = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    campaign_id = table.Column<long>(type: "bigint", nullable: true),
                    form_id = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    form_name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    full_name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    phone = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    email = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    answers = table.Column<string>(type: "text", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    sent_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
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
                    table.PrimaryKey("pk_social_leads", x => x.id);
                    table.CheckConstraint("ck_social_leads_status", "`status` IN ('new', 'contacted', 'became_client', 'not_interested')");
                    table.ForeignKey(
                        name: "fk_social_leads_clients_client_id",
                        column: x => x.client_id,
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_social_leads_social_ad_campaigns_campaign_id",
                        column: x => x.campaign_id,
                        principalTable: "social_ad_campaigns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_leads_users_handled_by_id",
                        column: x => x.handled_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "code", "description", "domain_code" },
                values: new object[,]
                {
                    { "social_ads:manage", "See the company's Facebook and Instagram ads and what they spend, boost posts, stop ads and set the spending caps", "social" },
                    { "social_leads:view", "See the people who filled in the company's ad forms (leads) and mark how each was handled", "social" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "permission_code", "role_code" },
                values: new object[,]
                {
                    { "social_ads:manage", "super_admin" },
                    { "social_leads:view", "super_admin" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_campaigns_created_by_id",
                table: "social_ad_campaigns",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_campaigns_external_id",
                table: "social_ad_campaigns",
                column: "external_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_campaigns_status_starts_at",
                table: "social_ad_campaigns",
                columns: new[] { "status", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_campaigns_target_id",
                table: "social_ad_campaigns",
                column: "target_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_metrics_campaign_id_day",
                table: "social_ad_metrics",
                columns: new[] { "campaign_id", "day" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_metrics_day",
                table: "social_ad_metrics",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_campaign_id",
                table: "social_leads",
                column: "campaign_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_client_id",
                table: "social_leads",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_external_id",
                table: "social_leads",
                column: "external_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_handled_by_id",
                table: "social_leads",
                column: "handled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_status_sent_at",
                table: "social_leads",
                columns: new[] { "status", "sent_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_ad_metrics");

            migrationBuilder.DropTable(
                name: "social_leads");

            migrationBuilder.DropTable(
                name: "social_ad_campaigns");

            // grants and revokes made to people go before the permissions themselves
            migrationBuilder.Sql("DELETE FROM `user_permission_overrides` WHERE `permission_code` IN ('social_ads:manage', 'social_leads:view');");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "social_ads:manage", "super_admin" });

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumns: new[] { "permission_code", "role_code" },
                keyValues: new object[] { "social_leads:view", "super_admin" });

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "social_ads:manage");

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "code",
                keyValue: "social_leads:view");

            migrationBuilder.DropColumn(
                name: "ad_cap_per_boost",
                table: "social_settings");

            migrationBuilder.DropColumn(
                name: "ad_cap_per_month",
                table: "social_settings");
        }
    }
}
