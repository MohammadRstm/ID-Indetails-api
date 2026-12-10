using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySqlConnector;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Data;

/// <summary>
/// The SocialAnalyticsData migration on a database that already has posts out and figures read, as production does:
/// its own database, migrated to the migration before, given posts and readings, then migrated the rest of the way
/// and back.
/// </summary>
public sealed class SocialAnalyticsDataMigrationTests
{
    private const string DatabaseName = "idi_test_social_items";
    private const string Before = "20261210231000_SocialMetricChecks";

    [Fact]
    public async Task Every_place_that_is_out_becomes_an_item_and_its_figures_stay_with_it()
    {
        await using var admin = new MySqlConnection(TestDatabaseSettings.AdminConnectionString());
        await admin.OpenAsync();
        await ExecuteAsync(admin, $"DROP DATABASE IF EXISTS `{DatabaseName}`; CREATE DATABASE `{DatabaseName}`;");
        try
        {
            var connectionString = MigratedDatabaseFixture.ConnectionTo(DatabaseName);
            await using var context = MigratedDatabaseFixture.NewContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(Before);

            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync();
            // posts, accounts and people play no part: only the places, what they carry and their readings
            await ExecuteAsync(connection, "SET FOREIGN_KEY_CHECKS = 0;\n" + string.Concat(
                Account(1, "facebook"), Account(2, "instagram"),
                Asset(1, "photo"), Asset(2, "video"), Asset(3, "photo"),
                Media(post: 10, asset: 1, position: 0),
                Media(post: 11, asset: 1, position: 0), Media(post: 11, asset: 3, position: 1),
                Media(post: 12, asset: 2, position: 0),
                Media(post: 13, asset: 2, position: 0),
                Media(post: 14, asset: 1, position: 0),
                // ids far apart and out of order, as years of posts leave them
                Target(7, post: 10, account: 1, "feed", "published", "fb-7", "2026-11-01 08:00:00"),
                Target(3, post: 11, account: 2, "feed", "published", "ig-3", "2026-11-20 08:00:00"),
                Target(40, post: 12, account: 2, "reel", "published", "ig-40", "2026-12-01 08:00:00"),
                Target(41, post: 13, account: 2, "feed", "published", "ig-41", "2026-12-02 08:00:00"),
                Target(42, post: 14, account: 2, "story", "published", "ig-42", "2026-12-03 08:00:00"),
                Target(43, post: 15, account: 1, "feed", "published", "fb-43", "2026-12-04 08:00:00"),
                // never went out: no item
                Target(50, post: 16, account: 1, "feed", "pending", null, null),
                Reading(target: 7, "2026-11-02", reach: 100), Reading(target: 7, "2026-12-05", reach: 900),
                Reading(target: 3, "2026-11-20", reach: 30),
                "INSERT INTO `social_ad_campaigns` (`id`, `name`, `goal`, `status`, `step`, `currency`, `housing`, `from_hourline`, `target_id`, `created_at`, `updated_at`) " +
                "VALUES (1, 'Boost', 'seen', 'active', 'live', 'USD', 0, 1, 3, '2026-11-21 08:00:00', '2026-11-21 08:00:00');\n"));
            await ExecuteAsync(connection, "SET FOREIGN_KEY_CHECKS = 1;");

            await migrator.MigrateAsync("20261210232000_SocialAnalyticsData");

            (await RowsAsync(connection, "SELECT `id`, `target_id`, `account_id`, `external_id`, `format`, `boosted` FROM `social_published_items` ORDER BY `id`")).ShouldBe(
            [
                "3|3|2|ig-3|carousel|1",
                "7|7|1|fb-7|picture|0",
                "40|40|2|ig-40|reel|0",
                "41|41|2|ig-41|video|0",
                "42|42|2|ig-42|story|0",
                "43|43|1|fb-43|text|0",
            ]);
            // each reading still belongs to what it was read for, with its age when read and whether it had settled
            (await RowsAsync(connection, "SELECT `item_id`, `day`, `reach`, `age_days`, `settled` FROM `social_post_metrics` ORDER BY `item_id`, `day`")).ShouldBe(
            [
                "3|2026-11-20|30|0|0",
                "7|2026-11-02|100|1|0",
                "7|2026-12-05|900|34|1",
            ]);
            // the next item, one found on the platform, gets an id no place has
            await ExecuteAsync(connection,
                "INSERT INTO `social_published_items` (`account_id`, `external_id`, `format`, `published_at`, `boosted`, `created_at`) " +
                "VALUES (2, 'ig-found', 'picture', '2026-12-06 08:00:00', 0, '2026-12-06 08:00:00');" +
                "INSERT INTO `social_post_metrics` (`item_id`, `day`, `reach`, `settled`, `fetched_at`) SELECT `id`, '2026-12-07', 5, 0, '2026-12-07 08:00:00' FROM `social_published_items` WHERE `external_id` = 'ig-found';");
            (await RowsAsync(connection, "SELECT `id` > 43 FROM `social_published_items` WHERE `external_id` = 'ig-found'")).ShouldBe(["1"]);

            // going back, the figures return to their places; those of something not made in Hourline have nowhere to go
            await migrator.MigrateAsync(Before);
            (await RowsAsync(connection, "SELECT `target_id`, `day`, `reach` FROM `social_post_metrics` ORDER BY `target_id`, `day`")).ShouldBe(
            [
                "3|2026-11-20|30",
                "7|2026-11-02|100",
                "7|2026-12-05|900",
            ]);
        }
        finally
        {
            await ExecuteAsync(admin, $"DROP DATABASE IF EXISTS `{DatabaseName}`;");
        }
    }

    private static string Account(long id, string platform)
        => "INSERT INTO `social_accounts` (`id`, `platform`, `external_id`, `name`, `status`, `last_checked_at`, `created_at`) " +
            $"VALUES ({id}, '{platform}', 'acc-{id}', 'ID InDetails', 'ok', '2026-10-01 08:00:00', '2026-10-01 08:00:00');\n";

    private static string Asset(long id, string kind)
        => "INSERT INTO `social_assets` (`id`, `content_type`, `created_at`, `kind`, `name`, `original_bytes`, `source`, `status`, `stored_bytes`, `uploaded_by_id`) " +
            $"VALUES ({id}, 'image/jpeg', '2026-10-01 08:00:00', '{kind}', 'asset-{id}', 1, 'upload', 'ready', 1, 1);\n";

    private static string Media(long post, long asset, int position)
        => $"INSERT INTO `social_post_media` (`post_id`, `asset_id`, `position`) VALUES ({post}, {asset}, {position});\n";

    private static string Target(long id, long post, long account, string placement, string status, string? externalId, string? publishedAt)
        => "INSERT INTO `social_post_targets` (`id`, `post_id`, `account_id`, `placement`, `status`, `attempts`, `external_id`, `published_at`) " +
            $"VALUES ({id}, {post}, {account}, '{placement}', '{status}', 0, {Quoted(externalId)}, {Quoted(publishedAt)});\n";

    private static string Reading(long target, string day, long reach)
        => $"INSERT INTO `social_post_metrics` (`target_id`, `day`, `reach`, `fetched_at`) VALUES ({target}, '{day}', {reach}, '{day} 09:00:00');\n";

    private static string Quoted(string? value) => value is null ? "NULL" : $"'{value}'";

    private static async Task<List<string>> RowsAsync(MySqlConnection connection, string sql)
    {
        var rows = new List<string>();
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i) switch
            {
                DateTime date => date.ToString("yyyy-MM-dd"),
                DateOnly date => date.ToString("yyyy-MM-dd"),
                bool flag => flag ? "1" : "0",
                var other => Convert.ToString(other, System.Globalization.CultureInfo.InvariantCulture),
            })));
        }

        return rows;
    }

    private static async Task ExecuteAsync(MySqlConnection connection, string sql)
    {
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
