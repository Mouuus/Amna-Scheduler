using System.Buffers.Text;
using System.Security.Cryptography;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using AmnaScheduler.Api.Scheduling;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AmnaScheduler.Api.Bookings;

public enum BookingError
{
    NotFound,
    SlotUnavailable,
    CancelWindowClosed,
    NotActive,
    LimitReached,
}

/// <summary>Who is acting: clients may only touch their own bookings; the coach (Admin) may touch any.</summary>
public record BookingActor(int UserId, bool IsAdmin);

public record BookingResult(PublicBookingDto? Booking, BookingError? Error)
{
    public static BookingResult Ok(PublicBookingDto booking) => new(booking, null);
    public static BookingResult Fail(BookingError error) => new(null, error);
}

public class BookingService(AppDbContext db, SlotService slots, TimeProvider clock)
{
    public async Task<BookingResult> CreateAsync(int userId, CreateBookingRequest request, CancellationToken ct)
    {
        var startUtc = BookingValidation.AsUtc(request.StartUtc);
        var chain = await slots.FindConsecutiveSlotsAsync(startUtc, request.SlotCount, ct);
        if (chain is null) return BookingResult.Fail(BookingError.SlotUnavailable);

        var now = clock.GetUtcNow().UtcDateTime;
        var phone = BookingValidation.NormalizePhone(request.Phone);

        // Serialize bookings per phone number so two parallel requests can't both
        // slip under the per-client limit. The lock is released at commit/rollback.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({phone}))", ct);

        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        var client = await db.Clients.FirstOrDefaultAsync(c => c.UserId == userId, ct);
        if (client is null)
        {
            client = new Client { UserId = userId, FullName = user.FullName, CreatedAt = now };
            db.Clients.Add(client);
        }

        // The limit counts this account and anyone else booking with the same phone number.
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var clientId = client.Id;
        var upcomingSlots = await db.Bookings
            .Where(b => b.Status == BookingStatus.Confirmed && b.EndUtc > now)
            .Where(b => b.Client!.Phone == phone || (clientId != 0 && b.ClientId == clientId))
            .SumAsync(b => b.SlotCount, ct);
        if (upcomingSlots + request.SlotCount > settings.MaxUpcomingSlotsPerClient)
            return BookingResult.Fail(BookingError.LimitReached);

        // Keep the profile up to date with what they entered this time.
        var language = request.Language == "en" ? AppLanguage.En : AppLanguage.Ar;
        client.FullName = request.FullName!.Trim();
        client.Phone = phone;
        client.Email = user.Email;
        client.PreferredLanguage = language;

        var booking = new Booking
        {
            Client = client,
            StartUtc = chain[0].StartUtc,
            EndUtc = chain[^1].EndUtc,
            SlotCount = chain.Count,
            Status = BookingStatus.Confirmed,
            PaymentStatus = PaymentStatus.Unpaid,
            ClientNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ManageToken = NewToken(),
            Language = language,
            CreatedAt = now,
        };
        db.Bookings.Add(booking);

        if (!await TrySaveAsync(ct)) return BookingResult.Fail(BookingError.SlotUnavailable);
        await tx.CommitAsync(ct);
        return BookingResult.Ok(await ToDtoAsync(booking, ct));
    }

    public async Task<BookingResult> GetAsync(BookingActor actor, string token, CancellationToken ct)
    {
        var booking = await FindAsync(actor, token, ct);
        return booking is null ? BookingResult.Fail(BookingError.NotFound) : BookingResult.Ok(await ToDtoAsync(booking, ct));
    }

    public async Task<BookingResult> CancelAsync(BookingActor actor, string token, CancellationToken ct)
    {
        var booking = await FindAsync(actor, token, ct);
        if (booking is null) return BookingResult.Fail(BookingError.NotFound);
        if (booking.Status != BookingStatus.Confirmed) return BookingResult.Fail(BookingError.NotActive);
        if (!await CanChangeAsync(booking, ct)) return BookingResult.Fail(BookingError.CancelWindowClosed);

        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return BookingResult.Ok(await ToDtoAsync(booking, ct));
    }

    public async Task<BookingResult> RescheduleAsync(BookingActor actor, string token, DateTime newStartUtc, CancellationToken ct)
    {
        var booking = await FindAsync(actor, token, ct);
        if (booking is null) return BookingResult.Fail(BookingError.NotFound);
        if (booking.Status != BookingStatus.Confirmed) return BookingResult.Fail(BookingError.NotActive);
        if (!await CanChangeAsync(booking, ct)) return BookingResult.Fail(BookingError.CancelWindowClosed);

        // A 2-hour booking moves as a whole, so it needs the same number of free slots in a row.
        var chain = await slots.FindConsecutiveSlotsAsync(
            BookingValidation.AsUtc(newStartUtc), booking.SlotCount, ct, excludeBookingId: booking.Id);
        if (chain is null) return BookingResult.Fail(BookingError.SlotUnavailable);

        booking.StartUtc = chain[0].StartUtc;
        booking.EndUtc = chain[^1].EndUtc;
        booking.ReminderSentAt = null;
        if (!await TrySaveAsync(ct)) return BookingResult.Fail(BookingError.SlotUnavailable);
        return BookingResult.Ok(await ToDtoAsync(booking, ct));
    }

    public async Task<BookingResult> SetPaymentReferenceAsync(BookingActor actor, string token, string reference, CancellationToken ct)
    {
        var booking = await FindAsync(actor, token, ct);
        if (booking is null) return BookingResult.Fail(BookingError.NotFound);
        if (booking.Status == BookingStatus.Cancelled) return BookingResult.Fail(BookingError.NotActive);

        booking.PaymentReference = reference.Trim();
        await db.SaveChangesAsync(ct);
        return BookingResult.Ok(await ToDtoAsync(booking, ct));
    }

    /// <summary>The signed-in client's bookings: upcoming first (soonest first), then past (latest first).</summary>
    public async Task<IReadOnlyList<PublicBookingDto>> ListMineAsync(int userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var bookings = await db.Bookings.Include(b => b.Client)
            .Where(b => b.Client!.UserId == userId)
            .OrderByDescending(b => b.StartUtc)
            .Take(100)
            .ToListAsync(ct);

        var ordered = bookings.Where(b => b.EndUtc > now).OrderBy(b => b.StartUtc)
            .Concat(bookings.Where(b => b.EndUtc <= now));
        var result = new List<PublicBookingDto>();
        foreach (var b in ordered) result.Add(await ToDtoAsync(b, ct));
        return result;
    }

    // Someone else's booking looks exactly like a missing one, so tokens can't be probed.
    private Task<Booking?> FindAsync(BookingActor actor, string token, CancellationToken ct) =>
        db.Bookings.Include(b => b.Client)
            .FirstOrDefaultAsync(b => b.ManageToken == token && (actor.IsAdmin || b.Client!.UserId == actor.UserId), ct);

    private async Task<bool> CanChangeAsync(Booking booking, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        return CanChange(booking, settings, clock.GetUtcNow().UtcDateTime);
    }

    private static bool CanChange(Booking booking, Settings settings, DateTime nowUtc) =>
        booking.Status == BookingStatus.Confirmed
        && nowUtc < booking.StartUtc.AddHours(-settings.CancellationCutoffHours)
        && nowUtc < booking.StartUtc;

    /// <summary>Saves, turning a lost race for the same time into a "slot taken" result.</summary>
    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ExclusionViolation
        })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private async Task<PublicBookingDto> ToDtoAsync(Booking b, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var local = TimeZoneInfo.ConvertTimeFromUtc(b.StartUtc, tz);
        var localEnd = TimeZoneInfo.ConvertTimeFromUtc(b.EndUtc, tz);

        return new PublicBookingDto(
            b.ManageToken,
            b.StartUtc,
            b.EndUtc,
            DateOnly.FromDateTime(local),
            TimeOnly.FromDateTime(local),
            TimeOnly.FromDateTime(localEnd),
            b.SlotCount,
            b.Status.ToString(),
            b.PaymentStatus.ToString(),
            b.PaymentReference,
            b.Client!.FullName,
            b.Client.Phone,
            b.Language == AppLanguage.En ? "en" : "ar",
            CanChange(b, settings, clock.GetUtcNow().UtcDateTime),
            settings.SessionPriceEgp * b.SlotCount,
            settings.CallNumber,
            settings.VodafoneCashNumber,
            settings.WhatsAppNumber);
    }
}
