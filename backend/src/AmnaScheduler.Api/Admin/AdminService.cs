using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AmnaScheduler.Api.Admin;

public enum AdminError
{
    NotFound,
    NotStarted,
    SlotUnavailable,
}

public record AdminResult<T>(T? Value, AdminError? Error)
{
    public static AdminResult<T> Ok(T value) => new(value, default);
    public static AdminResult<T> Fail(AdminError error) => new(default, error);
}

/// <summary>Everything the coach does from the admin portal.</summary>
public class AdminService(AppDbContext db, NoteProtector notes, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ---- Bookings ----

    /// <summary>Bookings whose Cairo date falls in [from, to], soonest first.</summary>
    public async Task<IReadOnlyList<AdminBookingDto>> ListBookingsAsync(DateOnly from, DateOnly to, BookingStatus? status, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), tz);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);

        var query = db.Bookings.AsNoTracking().Include(b => b.Client)
            .Where(b => b.StartUtc >= fromUtc && b.StartUtc < toUtc);
        if (status is { } s) query = query.Where(b => b.Status == s);

        var bookings = await query.OrderBy(b => b.StartUtc).Take(500).ToListAsync(ct);
        return bookings.Select(b => ToDto(b, settings, tz)).ToList();
    }

    public async Task<AdminSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, tz));
        var todayStart = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(TimeOnly.MinValue), tz);
        var tomorrowStart = TimeZoneInfo.ConvertTimeToUtc(today.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);
        var weekEnd = TimeZoneInfo.ConvertTimeToUtc(today.AddDays(8).ToDateTime(TimeOnly.MinValue), tz);

        var active = db.Bookings.Where(b => b.Status == BookingStatus.Confirmed);
        var todayCount = await active.CountAsync(b => b.StartUtc >= todayStart && b.StartUtc < tomorrowStart, ct);
        var weekCount = await active.CountAsync(b => b.StartUtc >= todayStart && b.StartUtc < weekEnd, ct);

        // Money still owed: sessions that happened or are still coming, not yet paid.
        var unpaid = await db.Bookings
            .Where(b => b.PaymentStatus == PaymentStatus.Unpaid
                        && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Completed))
            .Select(b => b.SlotCount)
            .ToListAsync(ct);

        return new AdminSummaryDto(todayCount, weekCount, unpaid.Count, unpaid.Sum() * settings.SessionPriceEgp);
    }

    public async Task<AdminResult<AdminBookingDto>> SetStatusAsync(int id, BookingStatus status, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(b => b.Client).FirstOrDefaultAsync(b => b.Id == id, ct);
        if (booking is null) return AdminResult<AdminBookingDto>.Fail(AdminError.NotFound);

        // "Done" and "didn't call" only make sense once the session time has come.
        if (status is BookingStatus.Completed or BookingStatus.NoShow && Now < booking.StartUtc)
            return AdminResult<AdminBookingDto>.Fail(AdminError.NotStarted);

        booking.Status = status;
        booking.CancelledAt = status == BookingStatus.Cancelled ? booking.CancelledAt ?? Now : null;

        // Restoring a cancelled booking can collide with someone who booked the freed time.
        if (!await TrySaveAsync(ct)) return AdminResult<AdminBookingDto>.Fail(AdminError.SlotUnavailable);
        return AdminResult<AdminBookingDto>.Ok(await ToDtoAsync(booking, ct));
    }

    public async Task<AdminResult<AdminBookingDto>> SetPaymentAsync(int id, PaymentStatus status, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(b => b.Client).FirstOrDefaultAsync(b => b.Id == id, ct);
        if (booking is null) return AdminResult<AdminBookingDto>.Fail(AdminError.NotFound);

        booking.PaymentStatus = status;
        booking.PaidAt = status == PaymentStatus.Unpaid ? null : booking.PaidAt ?? Now;
        await db.SaveChangesAsync(ct);
        return AdminResult<AdminBookingDto>.Ok(await ToDtoAsync(booking, ct));
    }

    public async Task<AdminResult<AdminBookingDto>> SetNoteAsync(int id, string? note, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(b => b.Client).FirstOrDefaultAsync(b => b.Id == id, ct);
        if (booking is null) return AdminResult<AdminBookingDto>.Fail(AdminError.NotFound);

        booking.AdminNote = notes.Protect(string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        await db.SaveChangesAsync(ct);
        return AdminResult<AdminBookingDto>.Ok(await ToDtoAsync(booking, ct));
    }

    // ---- Availability ----

    public async Task<AvailabilityDto> GetAvailabilityAsync(CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, tz));

        var weekly = await db.WeeklyAvailability.AsNoTracking()
            .OrderBy(w => w.DayOfWeek).ThenBy(w => w.StartTime)
            .Select(w => new WeeklyRuleDto(w.DayOfWeek, w.StartTime, w.EndTime))
            .ToListAsync(ct);
        var overrides = await db.AvailabilityOverrides.AsNoTracking()
            .Where(o => o.Date >= today)
            .OrderBy(o => o.Date).ThenBy(o => o.StartTime)
            .ToListAsync(ct);
        return new AvailabilityDto(weekly, overrides.Select(ToDto).ToList());
    }

    /// <summary>Replaces the whole weekly schedule. Existing bookings are kept either way.</summary>
    public async Task<AvailabilityDto> ReplaceWeeklyAsync(IReadOnlyList<WeeklyRuleDto> rules, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.WeeklyAvailability.ExecuteDeleteAsync(ct);
        db.WeeklyAvailability.AddRange(rules.Select(r => new WeeklyAvailability
        {
            DayOfWeek = r.DayOfWeek,
            StartTime = r.StartTime,
            EndTime = r.EndTime,
        }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetAvailabilityAsync(ct);
    }

    public async Task<OverrideDto> AddOverrideAsync(CreateOverrideRequest r, OverrideType type, CancellationToken ct)
    {
        var entity = new AvailabilityOverride
        {
            Date = r.Date,
            Type = type,
            StartTime = r.StartTime,
            EndTime = r.EndTime,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
        };
        db.AvailabilityOverrides.Add(entity);
        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<bool> DeleteOverrideAsync(int id, CancellationToken ct) =>
        await db.AvailabilityOverrides.Where(o => o.Id == id).ExecuteDeleteAsync(ct) > 0;

    // ---- Settings ----

    public async Task<SettingsDto> GetSettingsAsync(CancellationToken ct)
    {
        var s = await db.Settings.AsNoTracking().SingleAsync(ct);
        return new SettingsDto(s.SessionMinutes, s.StartIntervalMinutes, s.BufferMinutes, s.MinNoticeHours, s.MaxDaysAhead,
            s.CancellationCutoffHours, s.ReminderHoursBefore, s.MaxUpcomingSlotsPerClient, s.SessionPriceEgp,
            s.VodafoneCashNumber, s.CallNumber, s.WhatsAppNumber, s.TimeZone);
    }

    /// <summary>Changes apply to new bookings; existing bookings keep their times and price.</summary>
    public async Task<SettingsDto> UpdateSettingsAsync(SettingsDto r, CancellationToken ct)
    {
        var s = await db.Settings.SingleAsync(ct);
        s.SessionMinutes = r.SessionMinutes;
        s.StartIntervalMinutes = r.StartIntervalMinutes;
        s.BufferMinutes = r.BufferMinutes;
        s.MinNoticeHours = r.MinNoticeHours;
        s.MaxDaysAhead = r.MaxDaysAhead;
        s.CancellationCutoffHours = r.CancellationCutoffHours;
        s.ReminderHoursBefore = r.ReminderHoursBefore;
        s.MaxUpcomingSlotsPerClient = r.MaxUpcomingSlotsPerClient;
        s.SessionPriceEgp = r.SessionPriceEgp;
        s.VodafoneCashNumber = BookingValidation.NormalizePhone(r.VodafoneCashNumber);
        s.CallNumber = BookingValidation.NormalizePhone(r.CallNumber);
        s.WhatsAppNumber = string.IsNullOrWhiteSpace(r.WhatsAppNumber) ? "" : BookingValidation.NormalizePhone(r.WhatsAppNumber);
        // TimeZone is fixed to Africa/Cairo; it isn't editable.
        await db.SaveChangesAsync(ct);
        return await GetSettingsAsync(ct);
    }

    // ---- Clients ----

    public async Task<IReadOnlyList<AdminClientDto>> ListClientsAsync(string? search, CancellationToken ct)
    {
        var now = Now;
        var query = db.Clients.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var phone = BookingValidation.NormalizePhone(term);
            query = query.Where(c => EF.Functions.ILike(c.FullName, $"%{term}%")
                                     || (c.Email != null && EF.Functions.ILike(c.Email, $"%{term}%"))
                                     || c.Phone.Contains(phone));
        }

        // Sort before projecting (EF can't translate ordering on a constructed record).
        // Clients with sessions first, most recent first; Postgres would otherwise put "no sessions" (NULL) on top.
        return await query
            .OrderByDescending(c => c.Bookings.Any(b => b.Status != BookingStatus.Cancelled))
            .ThenByDescending(c => c.Bookings.Where(b => b.Status != BookingStatus.Cancelled).Max(b => (DateTime?)b.StartUtc))
            .ThenBy(c => c.FullName)
            .Take(300)
            .Select(c => new AdminClientDto(
                c.Id,
                c.FullName,
                c.Phone,
                c.Email,
                c.UserId != null,
                c.Bookings.Count(b => b.Status != BookingStatus.Cancelled),
                c.Bookings.Count(b => b.Status == BookingStatus.Confirmed && b.EndUtc > now),
                c.Bookings.Count(b => b.PaymentStatus == PaymentStatus.Unpaid
                                      && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Completed)),
                c.Bookings.Where(b => b.Status != BookingStatus.Cancelled).Max(b => (DateTime?)b.StartUtc),
                c.CreatedAt))
            .ToListAsync(ct);
    }

    // ---- Helpers ----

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

    private async Task<AdminBookingDto> ToDtoAsync(Booking b, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking().SingleAsync(ct);
        return ToDto(b, settings, TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone));
    }

    private AdminBookingDto ToDto(Booking b, Settings settings, TimeZoneInfo tz)
    {
        var start = TimeZoneInfo.ConvertTimeFromUtc(b.StartUtc, tz);
        var end = TimeZoneInfo.ConvertTimeFromUtc(b.EndUtc, tz);
        return new AdminBookingDto(
            b.Id, b.ManageToken, b.StartUtc, b.EndUtc,
            DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), TimeOnly.FromDateTime(end),
            b.SlotCount, b.Status.ToString(), b.PaymentStatus.ToString(), b.PaymentReference, b.PaidAt,
            settings.SessionPriceEgp * b.SlotCount,
            b.ClientId, b.Client!.FullName, b.Client.Phone, b.Client.Email,
            b.ClientNote, notes.Unprotect(b.AdminNote),
            b.Language == AppLanguage.En ? "en" : "ar", b.CreatedAt, b.CancelledAt);
    }

    private static OverrideDto ToDto(AvailabilityOverride o) =>
        new(o.Id, o.Date, o.Type.ToString(), o.StartTime, o.EndTime, o.Note);
}
