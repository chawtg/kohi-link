using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KohiLink.Infrastructure.Identity.Migrations
{
    /// <inheritdoc />
    public partial class SuggestRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PlannedDepartureAt",
                table: "routes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TotalTravelTimeSeconds",
                table: "routes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TotalWaitingTimeSeconds",
                table: "routes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PlannedArrivalAt",
                table: "route_stops",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WaitingTimeSeconds",
                table: "route_stops",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "planning_runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_planning_runs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "planning_run_unassigned",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanningRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_planning_run_unassigned", x => x.Id);
                    table.ForeignKey(
                        name: "FK_planning_run_unassigned_bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_planning_run_unassigned_planning_runs_PlanningRunId",
                        column: x => x.PlanningRunId,
                        principalTable: "planning_runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_planning_run_unassigned_BookingId",
                table: "planning_run_unassigned",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_planning_run_unassigned_PlanningRunId_BookingId",
                table: "planning_run_unassigned",
                columns: new[] { "PlanningRunId", "BookingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_planning_runs_PickupDate_CreatedAt",
                table: "planning_runs",
                columns: new[] { "PickupDate", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "planning_run_unassigned");

            migrationBuilder.DropTable(
                name: "planning_runs");

            migrationBuilder.DropColumn(
                name: "PlannedDepartureAt",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "TotalTravelTimeSeconds",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "TotalWaitingTimeSeconds",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "PlannedArrivalAt",
                table: "route_stops");

            migrationBuilder.DropColumn(
                name: "WaitingTimeSeconds",
                table: "route_stops");
        }
    }
}
