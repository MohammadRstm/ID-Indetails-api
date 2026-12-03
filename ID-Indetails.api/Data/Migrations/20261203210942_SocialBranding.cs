using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// What the Social media area adds to its posts (docs/social-media.md, "The image editor"): the library picture
    /// the editor offers as the logo, and a closing line for captions. Two nullable columns on <c>social_settings</c>;
    /// no existing row changes.
    /// </summary>
    public partial class SocialBranding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "caption_sign_off",
                table: "social_settings",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "logo_asset_id",
                table: "social_settings",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_settings_logo_asset_id",
                table: "social_settings",
                column: "logo_asset_id");

            migrationBuilder.AddForeignKey(
                name: "fk_social_settings_social_assets_logo_asset_id",
                table: "social_settings",
                column: "logo_asset_id",
                principalTable: "social_assets",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_social_settings_social_assets_logo_asset_id",
                table: "social_settings");

            migrationBuilder.DropIndex(
                name: "ix_social_settings_logo_asset_id",
                table: "social_settings");

            migrationBuilder.DropColumn(
                name: "caption_sign_off",
                table: "social_settings");

            migrationBuilder.DropColumn(
                name: "logo_asset_id",
                table: "social_settings");
        }
    }
}
