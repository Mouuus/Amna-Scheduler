using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Endpoints;

public static class PublicEndpoints
{
    private const int MaxRangeDays = 62;

    public static void MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireRateLimiting("public");

        api.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        api.MapGet("/public/info", async (AppDbContext db, IConfiguration config, CancellationToken ct) =>
        {
            var s = await db.Settings.AsNoTracking().SingleAsync(ct);
            return Results.Ok(new
            {
                s.SessionMinutes,
                s.SessionPriceEgp,
                s.VodafoneCashNumber,
                s.CallNumber,
                s.WhatsAppNumber,
                s.CancellationCutoffHours,
                s.MaxDaysAhead,
                s.MaxUpcomingSlotsPerClient,
                MaxSlotsPerBooking = Math.Min(BookingValidation.MaxSlotsPerBooking, s.MaxUpcomingSlotsPerClient),
                s.TimeZone,
                // Public by design: Google Sign-In needs it in the browser.
                GoogleClientId = config["Google:ClientId"] is { Length: > 0 } id ? id : null,
            });
        });

        api.MapGet("/slots", async (DateOnly from, DateOnly to, SlotService slots, CancellationToken ct) =>
        {
            if (to < from)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["'to' must not be before 'from'."] });
            if (to.DayNumber - from.DayNumber > MaxRangeDays)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["to"] = [$"Range is limited to {MaxRangeDays} days."] });

            var result = await slots.GetAvailableSlotsAsync(from, to, ct);
            var byDay = result
                .GroupBy(s => s.LocalDate)
                .Select(g => new
                {
                    date = g.Key,
                    slots = g.Select(s => new { localStart = s.LocalStart, s.StartUtc, s.EndUtc })
                });
            return Results.Ok(byDay);
        });
    }
}
