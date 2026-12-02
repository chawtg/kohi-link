using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KohiLink.Infrastructure.Identity.Migrations
{
    /// <inheritdoc />
    public partial class RecordDriverStopArrival : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArrivedAt",
                table: "route_stops",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArrivedAt",
                table: "route_stops");
        }
    }
}
