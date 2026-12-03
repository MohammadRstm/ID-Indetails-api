using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SocialPosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "social_posts",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    caption = table.Column<string>(type: "text", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    pillar = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    scheduled_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    created_by_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    updated_by_id = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    submitted_by_id = table.Column<long>(type: "bigint", nullable: true),
                    submitted_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    approved_by_id = table.Column<long>(type: "bigint", nullable: true),
                    approved_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    by_proton = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    published_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    deleted_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_posts", x => x.id);
                    table.CheckConstraint("ck_social_posts_scheduled_at", "`status` IN ('draft', 'awaiting_approval') OR `scheduled_at` IS NOT NULL");
                    table.CheckConstraint("ck_social_posts_status", "`status` IN ('draft', 'awaiting_approval', 'scheduled', 'publishing', 'published', 'partly_published', 'failed')");
                    table.ForeignKey(
                        name: "fk_social_posts_users_approved_by_id",
                        column: x => x.approved_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_posts_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_posts_users_submitted_by_id",
                        column: x => x.submitted_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_posts_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_post_media",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    post_id = table.Column<long>(type: "bigint", nullable: false),
                    asset_id = table.Column<long>(type: "bigint", nullable: false),
                    position = table.Column<int>(type: "int", nullable: false),
                    alt_text = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_post_media", x => x.id);
                    table.ForeignKey(
                        name: "fk_social_post_media_social_assets_asset_id",
                        column: x => x.asset_id,
                        principalTable: "social_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_post_media_social_posts_post_id",
                        column: x => x.post_id,
                        principalTable: "social_posts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_post_targets",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    post_id = table.Column<long>(type: "bigint", nullable: false),
                    account_id = table.Column<long>(type: "bigint", nullable: false),
                    placement = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    caption = table.Column<string>(type: "text", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    progress = table.Column<string>(type: "text", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    external_id = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    permalink = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    attempts = table.Column<int>(type: "int", nullable: false),
                    next_attempt_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    error_message = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    publishing_started_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true),
                    published_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_post_targets", x => x.id);
                    table.CheckConstraint("ck_social_post_targets_attempts", "`attempts` >= 0");
                    table.CheckConstraint("ck_social_post_targets_placement", "`placement` IN ('feed', 'story', 'reel')");
                    table.CheckConstraint("ck_social_post_targets_status", "`status` IN ('pending', 'publishing', 'published', 'failed', 'unknown', 'missed')");
                    table.ForeignKey(
                        name: "fk_social_post_targets_social_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "social_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_post_targets_social_posts_post_id",
                        column: x => x.post_id,
                        principalTable: "social_posts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_renders",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    post_media_id = table.Column<long>(type: "bigint", nullable: false),
                    shape = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    storage_key = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    width = table.Column<int>(type: "int", nullable: false),
                    height = table.Column<int>(type: "int", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    design_state = table.Column<string>(type: "mediumtext", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_renders", x => x.id);
                    table.CheckConstraint("ck_social_renders_shape", "`shape` IN ('feed', 'vertical')");
                    table.ForeignKey(
                        name: "fk_social_renders_social_post_media_post_media_id",
                        column: x => x.post_media_id,
                        principalTable: "social_post_media",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_social_post_media_asset_id",
                table: "social_post_media",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_post_media_post_id_asset_id",
                table: "social_post_media",
                columns: new[] { "post_id", "asset_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_post_targets_account_id",
                table: "social_post_targets",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_post_targets_post_id_account_id_placement",
                table: "social_post_targets",
                columns: new[] { "post_id", "account_id", "placement" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_post_targets_status",
                table: "social_post_targets",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_approved_by_id",
                table: "social_posts",
                column: "approved_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_created_by_id",
                table: "social_posts",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_deleted_at_created_at",
                table: "social_posts",
                columns: new[] { "deleted_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_status_scheduled_at",
                table: "social_posts",
                columns: new[] { "status", "scheduled_at" });

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_submitted_by_id",
                table: "social_posts",
                column: "submitted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_posts_updated_by_id",
                table: "social_posts",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_renders_post_media_id_shape",
                table: "social_renders",
                columns: new[] { "post_media_id", "shape" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_renders_storage_key",
                table: "social_renders",
                column: "storage_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_post_targets");

            migrationBuilder.DropTable(
                name: "social_renders");

            migrationBuilder.DropTable(
                name: "social_post_media");

            migrationBuilder.DropTable(
                name: "social_posts");
        }
    }
}
