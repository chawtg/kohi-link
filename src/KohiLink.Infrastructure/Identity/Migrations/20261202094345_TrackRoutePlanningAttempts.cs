using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KohiLink.Infrastructure.Identity.Migrations
{
    /// <inheritdoc />
    public partial class TrackRoutePlanningAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "planning_runs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Running");

            migrationBuilder.CreateIndex(
                name: "IX_planning_runs_CreatedAt",
                table: "planning_runs",
                column: "CreatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_planning_runs_CreatedAt",
                table: "planning_runs");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "planning_runs");
        }
    }
}
