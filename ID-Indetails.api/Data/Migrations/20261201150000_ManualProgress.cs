using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ID_Indetails.api.Data.Migrations
{
    /// <summary>
    /// A project's progress set by hand (1 December 2026): <c>projects.progress_set_at</c> and
    /// <c>progress_set_by_id</c>, null while the progress follows the requirements, as every existing project does.
    /// Set by <c>project:edit</c>; requirements then leave the percentage alone until it is put back to automatic.
    /// </summary>
    public partial class ManualProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "progress_set_at",
                table: "projects",
                type: "datetime(3)",
                precision: 3,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "progress_set_by_id",
                table: "projects",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_projects_progress_set_by_id",
                table: "projects",
                column: "progress_set_by_id");

            migrationBuilder.AddForeignKey(
                name: "fk_projects_users_progress_set_by_id",
                table: "projects",
                column: "progress_set_by_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_projects_users_progress_set_by_id",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_progress_set_by_id",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "progress_set_at",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "progress_set_by_id",
                table: "projects");
        }
    }
}
