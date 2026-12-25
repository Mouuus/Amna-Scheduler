using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AmnaScheduler.Api.Data.Migrations
{
    /// <summary>
    /// Active bookings may never overlap in time, whatever the slot settings.
    /// Complements the unique start-time index for half-hour start intervals.
    /// </summary>
    public partial class NoOverlappingBookings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE "Bookings"
                ADD CONSTRAINT "EX_Bookings_NoOverlap"
                EXCLUDE USING gist (tstzrange("StartUtc", "EndUtc") WITH &&)
                WHERE ("Status" <> 1);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""ALTER TABLE "Bookings" DROP CONSTRAINT "EX_Bookings_NoOverlap";""");
        }
    }
}
