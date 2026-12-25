using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Scheduling;

public class SlotService(AppDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<Slot>> GetAvailableSlotsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var rules = SlotRules.From(settings);

        var weekly = await db.WeeklyAvailability.AsNoTracking().ToListAsync(ct);
        var overrides = await db.AvailabilityOverrides.AsNoTracking()
            .Where(o => o.Date >= from && o.Date <= to)
            .ToListAsync(ct);

        // Pad the query window by a day each side so bookings near midnight
        // (and the buffer around them) are still seen.
        var windowStartUtc = from.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var windowEndUtc = to.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var busy = await db.Bookings.AsNoTracking()
            .Where(b => b.Status != BookingStatus.Cancelled && b.StartUtc < windowEndUtc && b.EndUtc > windowStartUtc)
            .Select(b => new BusyInterval(b.StartUtc, b.EndUtc))
            .ToListAsync(ct);

        return SlotGenerator.Generate(rules, weekly, overrides, busy, from, to, clock.GetUtcNow().UtcDateTime);
    }
}
