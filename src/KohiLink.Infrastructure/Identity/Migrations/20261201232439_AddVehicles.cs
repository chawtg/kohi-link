using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KohiLink.Infrastructure.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddVehicles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Registration = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    MaxLoadKg = table.Column<decimal>(type: "numeric", nullable: false),
                    CargoVolumeM3 = table.Column<decimal>(type: "numeric", nullable: false),
                    IsAvailable = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicles", x => x.Id);
                    table.CheckConstraint("CK_vehicles_CargoVolumeM3_Positive", "\"CargoVolumeM3\" > 0");
                    table.CheckConstraint("CK_vehicles_MaxLoadKg_Positive", "\"MaxLoadKg\" > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_Registration",
                table: "vehicles",
                column: "Registration",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vehicles");
        }
    }
}
