using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Campaigns (docs/social-media.md, "Campaigns"): the <c>social_campaigns</c> table, the campaign a post belongs
    /// to, and for a library picture brought in from a project's files, that project (with <c>project</c> as a source).
    /// Additive: no existing row changes.
    /// </summary>
    public partial class SocialCampaigns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_social_assets_source",
                table: "social_assets");

            migrationBuilder.AddColumn<long>(
                name: "campaign_id",
                table: "social_posts",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "project_id",
                table: "social_assets",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "social_campaigns",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    brief = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    website_project_id = table.Column<long>(type: "bigint", nullable: true),
                    project_id = table.Column<long>(type: "bigint", nullable: true),
                    by_proton = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_by_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_campaigns", x => x.id);
                    table.ForeignKey(
                        name: "fk_social_campaigns_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_campaigns_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_campaigns_website_projects_website_project_id",
                        column: x => x.website_project_id,
                        principalTable: "website_projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_campaign_id",
                table: "social_posts",
                column: "campaign_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_assets_project_id",
                table: "social_assets",
                column: "project_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_social_assets_source",
                table: "social_assets",
                sql: "`source` IN ('upload', 'website', 'project')");

            migrationBuilder.CreateIndex(
                name: "ix_social_campaigns_created_by_id",
                table: "social_campaigns",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_campaigns_deleted_at_created_at",
                table: "social_campaigns",
                columns: new[] { "deleted_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_social_campaigns_project_id",
                table: "social_campaigns",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_campaigns_website_project_id",
                table: "social_campaigns",
                column: "website_project_id");

            migrationBuilder.AddForeignKey(
                name: "fk_social_assets_projects_project_id",
                table: "social_assets",
                column: "project_id",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_social_posts_social_campaigns_campaign_id",
                table: "social_posts",
                column: "campaign_id",
                principalTable: "social_campaigns",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_social_assets_projects_project_id",
                table: "social_assets");

            migrationBuilder.DropForeignKey(
                name: "fk_social_posts_social_campaigns_campaign_id",
                table: "social_posts");

            migrationBuilder.DropTable(
                name: "social_campaigns");

            migrationBuilder.DropIndex(
                name: "ix_social_posts_campaign_id",
                table: "social_posts");

            migrationBuilder.DropIndex(
                name: "ix_social_assets_project_id",
                table: "social_assets");

            migrationBuilder.DropCheckConstraint(
                name: "ck_social_assets_source",
                table: "social_assets");

            migrationBuilder.DropColumn(
                name: "campaign_id",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "social_assets");

            // the narrower check would refuse them: a picture brought in from a project stays, as one that was uploaded
            migrationBuilder.Sql("UPDATE `social_assets` SET `source` = 'upload', `source_ref` = NULL WHERE `source` = 'project';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_social_assets_source",
                table: "social_assets",
                sql: "`source` IN ('upload', 'website')");
        }
    }
}
