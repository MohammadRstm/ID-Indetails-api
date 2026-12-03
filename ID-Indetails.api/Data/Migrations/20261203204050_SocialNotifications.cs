using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// Lets a person mute the new <c>social</c> group of pushes (docs/social-media.md, "Notifications"): the check on
    /// <c>user_notification_mutes.category</c> takes it. No table or row changes.
    /// </summary>
    public partial class SocialNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_notification_mutes_category",
                table: "user_notification_mutes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_notification_mutes_category",
                table: "user_notification_mutes",
                sql: "`category` IN ('work', 'requirements', 'projects', 'meetings', 'sites', 'money', 'people', 'messages', 'social')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // the narrower check would refuse them
            migrationBuilder.Sql("DELETE FROM `user_notification_mutes` WHERE `category` = 'social';");

            migrationBuilder.DropCheckConstraint(
                name: "ck_user_notification_mutes_category",
                table: "user_notification_mutes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_notification_mutes_category",
                table: "user_notification_mutes",
                sql: "`category` IN ('work', 'requirements', 'projects', 'meetings', 'sites', 'money', 'people', 'messages')");
        }
    }
}
