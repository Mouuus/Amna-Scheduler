using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AmnaScheduler.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiSlotBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxUpcomingSlotsPerClient",
                table: "Settings",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "SlotCount",
                table: "Bookings",
                type: "integer",
                nullable: false,
                defaultValue: 1); // existing bookings are single slots

            migrationBuilder.UpdateData(
                table: "Settings",
                keyColumn: "Id",
                keyValue: 1,
                column: "MaxUpcomingSlotsPerClient",
                value: 2);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaxUpcomingSlotsPerClient",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "SlotCount",
                table: "Bookings");
        }
    }
}
