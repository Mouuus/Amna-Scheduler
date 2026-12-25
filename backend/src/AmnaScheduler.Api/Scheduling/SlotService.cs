using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Scheduling;

public class SlotService(AppDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<Slot>> GetAvailableSlotsAsync(
        DateOnly from, DateOnly to, CancellationToken ct, int? excludeBookingId = null)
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
            .Where(b => excludeBookingId == null || b.Id != excludeBookingId)
            .Select(b => new BusyInterval(b.StartUtc, b.EndUtc))
            .ToListAsync(ct);

        return SlotGenerator.Generate(rules, weekly, overrides, busy, from, to, clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>
    /// Finds <paramref name="count"/> open back-to-back slots starting exactly at
    /// <paramref name="startUtc"/>, or null if any of them is not available.
    /// </summary>
    public async Task<IReadOnlyList<Slot>?> FindConsecutiveSlotsAsync(
        DateTime startUtc, int count, CancellationToken ct, int? excludeBookingId = null)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(startUtc, tz));

        var open = (await GetAvailableSlotsAsync(localDate, localDate, ct, excludeBookingId))
            .ToDictionary(s => s.StartUtc);

        var chain = new List<Slot>(count);
        var next = startUtc;
        for (var i = 0; i < count; i++)
        {
            if (!open.TryGetValue(next, out var slot)) return null;
            chain.Add(slot);
            next = slot.EndUtc;
        }
        return chain;
    }
}
