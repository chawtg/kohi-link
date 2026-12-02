using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KohiLink.Infrastructure.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverShifts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "driver_shifts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    ShiftDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_driver_shifts", x => x.Id);
                    table.CheckConstraint("CK_driver_shifts_EndAfterStart", "\"EndTime\" > \"StartTime\"");
                    table.ForeignKey(
                        name: "FK_driver_shifts_AspNetUsers_DriverId",
                        column: x => x.DriverId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_driver_shifts_vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_driver_shifts_DriverId_ShiftDate",
                table: "driver_shifts",
                columns: new[] { "DriverId", "ShiftDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_driver_shifts_VehicleId_ShiftDate",
                table: "driver_shifts",
                columns: new[] { "VehicleId", "ShiftDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "driver_shifts");
        }
    }
}
