using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Domain;

namespace AmnaScheduler.Api.Admin;

public record AdminBookingDto(
    int Id,
    string ManageToken,
    DateTime StartUtc,
    DateTime EndUtc,
    DateOnly LocalDate,
    TimeOnly LocalStart,
    TimeOnly LocalEnd,
    int SlotCount,
    string Status,
    string PaymentStatus,
    string? PaymentReference,
    DateTime? PaidAt,
    decimal PriceEgp,
    int ClientId,
    string ClientName,
    string Phone,
    string? Email,
    string? ClientNote,
    string? AdminNote,
    string Language,
    DateTime CreatedAt,
    DateTime? CancelledAt);

public record AdminSummaryDto(int Today, int Next7Days, int UnpaidCount, decimal UnpaidTotalEgp);

public record SetStatusRequest(string? Status);
public record SetPaymentRequest(string? Status);
public record SetNoteRequest(string? Note);

public record WeeklyRuleDto(DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime);
public record OverrideDto(int Id, DateOnly Date, string Type, TimeOnly? StartTime, TimeOnly? EndTime, string? Note);
public record CreateOverrideRequest(DateOnly Date, string? Type, TimeOnly? StartTime, TimeOnly? EndTime, string? Note);
public record AvailabilityDto(IReadOnlyList<WeeklyRuleDto> Weekly, IReadOnlyList<OverrideDto> Overrides);

public record SettingsDto(
    int SessionMinutes,
    int StartIntervalMinutes,
    int BufferMinutes,
    int MinNoticeHours,
    int MaxDaysAhead,
    int CancellationCutoffHours,
    int ReminderHoursBefore,
    int MaxUpcomingSlotsPerClient,
    decimal SessionPriceEgp,
    string? VodafoneCashNumber,
    string? CallNumber,
    string? WhatsAppNumber,
    string? TimeZone);

public record AdminClientDto(
    int Id,
    string FullName,
    string Phone,
    string? Email,
    bool HasAccount,
    int TotalBookings,
    int UpcomingBookings,
    int UnpaidBookings,
    DateTime? LastSessionUtc,
    DateTime CreatedAt);

public static class AdminValidation
{
    public const int MaxNoteLength = 2000;
    public const int MaxWeeklyRules = 30;

    private static bool IsEnd(TimeOnly start, TimeOnly end) => end > start || (end == TimeOnly.MinValue && start > TimeOnly.MinValue);
    private static int EndMinutes(TimeOnly end) => end == TimeOnly.MinValue ? 24 * 60 : end.Hour * 60 + end.Minute;

    public static Dictionary<string, string[]> ValidateWeekly(IReadOnlyList<WeeklyRuleDto> rules)
    {
        var errors = new Dictionary<string, string[]>();
        if (rules.Count > MaxWeeklyRules) errors["weekly"] = [$"At most {MaxWeeklyRules} ranges."];
        if (rules.Any(r => !Enum.IsDefined(r.DayOfWeek))) errors["dayOfWeek"] = ["Unknown day."];
        if (rules.Any(r => !IsEnd(r.StartTime, r.EndTime))) errors["endTime"] = ["End must be after start (00:00 means midnight)."];
        else
        {
            var overlapping = rules.GroupBy(r => r.DayOfWeek).Any(day =>
            {
                var sorted = day.OrderBy(r => r.StartTime).ToList();
                return sorted.Zip(sorted.Skip(1)).Any(p => EndMinutes(p.First.EndTime) > p.Second.StartTime.Hour * 60 + p.Second.StartTime.Minute);
            });
            if (overlapping) errors["weekly"] = ["Ranges on the same day must not overlap."];
        }
        return errors;
    }

    public static Dictionary<string, string[]> ValidateOverride(CreateOverrideRequest r, out OverrideType type)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Enum.TryParse(r.Type, ignoreCase: false, out type) || !Enum.IsDefined(type)) errors["type"] = ["Type must be Blocked or Extra."];
        var hasStart = r.StartTime is not null;
        var hasEnd = r.EndTime is not null;
        if (hasStart != hasEnd) errors["endTime"] = ["Give both start and end, or neither."];
        else if (hasStart && !IsEnd(r.StartTime!.Value, r.EndTime!.Value)) errors["endTime"] = ["End must be after start (00:00 means midnight)."];
        else if (!hasStart && type == OverrideType.Extra) errors["startTime"] = ["Extra hours need a start and end time."];
        if (r.Note?.Length > 200) errors["note"] = ["Note is too long."];
        return errors;
    }

    public static Dictionary<string, string[]> ValidateSettings(SettingsDto s)
    {
        var errors = new Dictionary<string, string[]>();
        void Range(string name, decimal value, decimal min, decimal max)
        {
            if (value < min || value > max) errors[name] = [$"Must be between {min} and {max}."];
        }
        Range("sessionMinutes", s.SessionMinutes, 15, 240);
        Range("startIntervalMinutes", s.StartIntervalMinutes, 15, 240);
        Range("bufferMinutes", s.BufferMinutes, 0, 120);
        Range("minNoticeHours", s.MinNoticeHours, 0, 168);
        Range("maxDaysAhead", s.MaxDaysAhead, 1, 180);
        Range("cancellationCutoffHours", s.CancellationCutoffHours, 0, 168);
        Range("reminderHoursBefore", s.ReminderHoursBefore, 1, 72);
        Range("maxUpcomingSlotsPerClient", s.MaxUpcomingSlotsPerClient, 1, 10);
        Range("sessionPriceEgp", s.SessionPriceEgp, 0, 100_000);
        if (!BookingValidation.IsValidPhone(BookingValidation.NormalizePhone(s.VodafoneCashNumber)))
            errors["vodafoneCashNumber"] = ["Enter a valid Egyptian mobile number."];
        if (!BookingValidation.IsValidPhone(BookingValidation.NormalizePhone(s.CallNumber)))
            errors["callNumber"] = ["Enter a valid Egyptian mobile number."];
        if (!string.IsNullOrWhiteSpace(s.WhatsAppNumber) && !BookingValidation.IsValidPhone(BookingValidation.NormalizePhone(s.WhatsAppNumber)))
            errors["whatsAppNumber"] = ["Enter a valid Egyptian mobile number, or leave it empty."];
        return errors;
    }
}
