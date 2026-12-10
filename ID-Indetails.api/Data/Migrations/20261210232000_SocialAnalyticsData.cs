using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SocialAnalyticsData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_social_post_metrics_social_post_targets_target_id",
                table: "social_post_metrics");

            migrationBuilder.RenameColumn(
                name: "target_id",
                table: "social_post_metrics",
                newName: "item_id");

            migrationBuilder.RenameIndex(
                name: "ix_social_post_metrics_target_id_day",
                table: "social_post_metrics",
                newName: "ix_social_post_metrics_item_id_day");

            migrationBuilder.AddColumn<int>(
                name: "age_days",
                table: "social_post_metrics",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "clicks",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "follows",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "link_clicks",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "nav_back",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "nav_exit",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "nav_forward",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "nav_next",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "paid_comments",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "paid_likes",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "paid_views",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "plays",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "profile_visits",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "replies",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "reposts",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "settled",
                table: "social_post_metrics",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "skip_rate",
                table: "social_post_metrics",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "views_followers",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "views_non_followers",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "watch_ms_avg",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "watch_ms_total",
                table: "social_post_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "frequency",
                table: "social_ad_metrics",
                type: "decimal(9,4)",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "link_clicks",
                table: "social_ad_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "post_engagements",
                table: "social_ad_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "video_plays",
                table: "social_ad_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "watch_ms_avg",
                table: "social_ad_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "item_id",
                table: "social_ad_campaigns",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "accounts_engaged",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "follows_gained",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "interactions",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "page_views",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "paid_views",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "profile_link_taps",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "reach_28d",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "reach_7d",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "unfollows",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "video_views",
                table: "social_account_metrics",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "social_account_breakdowns",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    account_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    metric = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    dimension = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    key = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_account_breakdowns", x => x.id);
                    table.CheckConstraint("ck_social_account_breakdowns_dimension", "`dimension` IN ('content_type', 'follow_type', 'contact_button')");
                    table.CheckConstraint("ck_social_account_breakdowns_metric", "`metric` IN ('reach', 'views', 'interactions')");
                    table.ForeignKey(
                        name: "fk_social_account_breakdowns_social_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "social_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_ad_breakdowns",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    campaign_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    dimension = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    key = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    spend = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    reach = table.Column<long>(type: "bigint", nullable: true),
                    impressions = table.Column<long>(type: "bigint", nullable: true),
                    clicks = table.Column<long>(type: "bigint", nullable: true),
                    results = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_ad_breakdowns", x => x.id);
                    table.CheckConstraint("ck_social_ad_breakdowns_dimension", "`dimension` IN ('platform', 'position', 'age_gender', 'country')");
                    table.ForeignKey(
                        name: "fk_social_ad_breakdowns_social_ad_campaigns_campaign_id",
                        column: x => x.campaign_id,
                        principalTable: "social_ad_campaigns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_audience_snapshots",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    account_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    audience = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    dimension = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    key = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_audience_snapshots", x => x.id);
                    table.CheckConstraint("ck_social_audience_snapshots_audience", "`audience` IN ('followers', 'engaged', 'reached')");
                    table.CheckConstraint("ck_social_audience_snapshots_dimension", "`dimension` IN ('country', 'city', 'age', 'gender', 'age_gender')");
                    table.ForeignKey(
                        name: "fk_social_audience_snapshots_social_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "social_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_follower_hours",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    account_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    hour = table.Column<int>(type: "int", nullable: false),
                    online = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_follower_hours", x => x.id);
                    table.CheckConstraint("ck_social_follower_hours_hour", "`hour` BETWEEN 0 AND 23");
                    table.ForeignKey(
                        name: "fk_social_follower_hours_social_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "social_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "social_published_items",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    account_id = table.Column<long>(type: "bigint", nullable: false),
                    external_id = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    target_id = table.Column<long>(type: "bigint", nullable: true),
                    format = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    published_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false),
                    permalink = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    caption = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    thumbnail_key = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    boosted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_published_items", x => x.id);
                    table.CheckConstraint("ck_social_published_items_format", "`format` IN ('picture', 'carousel', 'video', 'reel', 'story', 'text', 'link')");
                    table.ForeignKey(
                        name: "fk_social_published_items_social_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "social_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_social_published_items_social_post_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "social_post_targets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_campaigns_item_id",
                table: "social_ad_campaigns",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_account_breakdowns_account_id_day_metric_dimension_key",
                table: "social_account_breakdowns",
                columns: new[] { "account_id", "day", "metric", "dimension", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_ad_breakdowns_campaign_id_day_dimension_key",
                table: "social_ad_breakdowns",
                columns: new[] { "campaign_id", "day", "dimension", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_audience_snapshots_account_id_day_audience_dimension_",
                table: "social_audience_snapshots",
                columns: new[] { "account_id", "day", "audience", "dimension", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_follower_hours_account_id_day_hour",
                table: "social_follower_hours",
                columns: new[] { "account_id", "day", "hour" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_published_items_account_id_external_id",
                table: "social_published_items",
                columns: new[] { "account_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_published_items_published_at",
                table: "social_published_items",
                column: "published_at");

            migrationBuilder.CreateIndex(
                name: "ix_social_published_items_target_id",
                table: "social_published_items",
                column: "target_id",
                unique: true);

            // Every place that is out (and any place that already has figures) becomes an item with the place's own id,
            // so the figures' renamed column already points at the right item and no reading is touched.
            migrationBuilder.Sql("""
                INSERT INTO social_published_items
                    (id, account_id, external_id, target_id, format, published_at, permalink, caption, thumbnail_key, boosted, created_at)
                SELECT t.id, t.account_id, COALESCE(t.external_id, CONCAT('target-', t.id)), t.id,
                    CASE
                        WHEN t.placement = 'story' THEN 'story'
                        WHEN t.placement = 'reel' THEN 'reel'
                        WHEN (SELECT COUNT(*) FROM social_post_media pm WHERE pm.post_id = t.post_id) = 0 THEN 'text'
                        WHEN (SELECT a.kind FROM social_post_media pm JOIN social_assets a ON a.id = pm.asset_id
                              WHERE pm.post_id = t.post_id ORDER BY pm.position LIMIT 1) = 'video' THEN 'video'
                        WHEN (SELECT COUNT(*) FROM social_post_media pm WHERE pm.post_id = t.post_id) > 1 THEN 'carousel'
                        ELSE 'picture'
                    END,
                    COALESCE(t.published_at, UTC_TIMESTAMP(3)), t.permalink, NULL, NULL,
                    EXISTS (SELECT 1 FROM social_ad_campaigns c WHERE c.target_id = t.id), UTC_TIMESTAMP(3)
                FROM social_post_targets t
                WHERE (t.status = 'published' AND t.external_id IS NOT NULL AND t.published_at IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM social_post_metrics m WHERE m.item_id = t.id);
                """);

            // how old each thing was when read, in whole days (by the calendar the server stores, UTC), and whether it had settled
            migrationBuilder.Sql("""
                UPDATE social_post_metrics m
                JOIN social_published_items i ON i.id = m.item_id
                SET m.age_days = GREATEST(0, DATEDIFF(m.day, DATE(i.published_at))),
                    m.settled = DATEDIFF(m.day, DATE(i.published_at)) >= 28;
                """);

            migrationBuilder.AddForeignKey(
                name: "fk_social_ad_campaigns_social_published_items_item_id",
                table: "social_ad_campaigns",
                column: "item_id",
                principalTable: "social_published_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_social_post_metrics_social_published_items_item_id",
                table: "social_post_metrics",
                column: "item_id",
                principalTable: "social_published_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_social_ad_campaigns_social_published_items_item_id",
                table: "social_ad_campaigns");

            migrationBuilder.DropForeignKey(
                name: "fk_social_post_metrics_social_published_items_item_id",
                table: "social_post_metrics");

            // Figures go back to their place. Those of something not made in Hourline have no place to go back to.
            migrationBuilder.Sql("""
                DELETE m FROM social_post_metrics m
                JOIN social_published_items i ON i.id = m.item_id
                WHERE i.target_id IS NULL;
                """);
            // in two steps, so a place's id never meets another item's on the way
            migrationBuilder.Sql("""
                UPDATE social_post_metrics m JOIN social_published_items i ON i.id = m.item_id SET m.item_id = -i.target_id;
                """);
            migrationBuilder.Sql("UPDATE social_post_metrics SET item_id = -item_id;");

            migrationBuilder.DropTable(
                name: "social_account_breakdowns");

            migrationBuilder.DropTable(
                name: "social_ad_breakdowns");

            migrationBuilder.DropTable(
                name: "social_audience_snapshots");

            migrationBuilder.DropTable(
                name: "social_follower_hours");

            migrationBuilder.DropTable(
                name: "social_published_items");

            migrationBuilder.DropIndex(
                name: "ix_social_ad_campaigns_item_id",
                table: "social_ad_campaigns");

            migrationBuilder.DropColumn(
                name: "age_days",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "clicks",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "follows",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "link_clicks",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "nav_back",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "nav_exit",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "nav_forward",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "nav_next",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "paid_comments",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "paid_likes",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "paid_views",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "plays",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "profile_visits",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "replies",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "reposts",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "settled",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "skip_rate",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "views_followers",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "views_non_followers",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "watch_ms_avg",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "watch_ms_total",
                table: "social_post_metrics");

            migrationBuilder.DropColumn(
                name: "frequency",
                table: "social_ad_metrics");

            migrationBuilder.DropColumn(
                name: "link_clicks",
                table: "social_ad_metrics");

            migrationBuilder.DropColumn(
                name: "post_engagements",
                table: "social_ad_metrics");

            migrationBuilder.DropColumn(
                name: "video_plays",
                table: "social_ad_metrics");

            migrationBuilder.DropColumn(
                name: "watch_ms_avg",
                table: "social_ad_metrics");

            migrationBuilder.DropColumn(
                name: "item_id",
                table: "social_ad_campaigns");

            migrationBuilder.DropColumn(
                name: "accounts_engaged",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "follows_gained",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "interactions",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "page_views",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "paid_views",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "profile_link_taps",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "reach_28d",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "reach_7d",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "unfollows",
                table: "social_account_metrics");

            migrationBuilder.DropColumn(
                name: "video_views",
                table: "social_account_metrics");

            migrationBuilder.RenameColumn(
                name: "item_id",
                table: "social_post_metrics",
                newName: "target_id");

            migrationBuilder.RenameIndex(
                name: "ix_social_post_metrics_item_id_day",
                table: "social_post_metrics",
                newName: "ix_social_post_metrics_target_id_day");

            migrationBuilder.AddForeignKey(
                name: "fk_social_post_metrics_social_post_targets_target_id",
                table: "social_post_metrics",
                column: "target_id",
                principalTable: "social_post_targets",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
