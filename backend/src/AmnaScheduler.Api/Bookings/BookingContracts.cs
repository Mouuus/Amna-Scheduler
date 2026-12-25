using System.Net.Mail;
using System.Text.RegularExpressions;

namespace AmnaScheduler.Api.Bookings;

public record CreateBookingRequest(
    DateTime StartUtc,
    string? FullName,
    string? Phone,
    string? Email,
    string? Note,
    string? Language,
    bool Consent,
    int SlotCount = 1);

public record RescheduleRequest(DateTime StartUtc);

public record PaymentReferenceRequest(string? Reference);

/// <summary>What the client sees about their own booking. Never includes the coach's private notes.</summary>
public record PublicBookingDto(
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
    string FullName,
    string Phone,
    string Language,
    bool CanCancel,
    /// <summary>Total for all slots in the booking.</summary>
    decimal PriceEgp,
    string CallNumber,
    string VodafoneCashNumber,
    string WhatsAppNumber);

public static partial class BookingValidation
{
    public const int MaxNameLength = 200;
    public const int MaxNoteLength = 1000;
    public const int MaxReferenceLength = 100;

    /// <summary>A booking covers one slot or two back-to-back slots (a 2-hour session).</summary>
    public const int MaxSlotsPerBooking = 2;

    // Egyptian mobile: 010, 011, 012 or 015 followed by 8 digits.
    [GeneratedRegex(@"^01[0125]\d{8}$")]
    private static partial Regex EgyptianMobile();

    /// <summary>Accepts common ways people type their number (+20, spaces, dashes) and returns 01XXXXXXXXX.</summary>
    public static string NormalizePhone(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("0020")) digits = digits[3..];
        else if (digits.StartsWith("20") && digits.Length == 12) digits = digits[1..];
        return digits;
    }

    public static bool IsValidPhone(string phone) => EgyptianMobile().IsMatch(phone);

    public static Dictionary<string, string[]> Validate(CreateBookingRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        var name = r.FullName?.Trim() ?? "";
        if (name.Length < 2 || name.Length > MaxNameLength)
            errors["fullName"] = ["Name is required."];
        if (!IsValidPhone(NormalizePhone(r.Phone)))
            errors["phone"] = ["Enter an Egyptian mobile number like 01012345678."];
        if (!string.IsNullOrWhiteSpace(r.Email) && !MailAddress.TryCreate(r.Email.Trim(), out _))
            errors["email"] = ["Email address is not valid."];
        if (r.Note is { Length: > MaxNoteLength })
            errors["note"] = [$"Note is limited to {MaxNoteLength} characters."];
        if (r.Language is not (null or "ar" or "en"))
            errors["language"] = ["Language must be 'ar' or 'en'."];
        if (!r.Consent)
            errors["consent"] = ["Consent is required."];
        if (r.SlotCount is < 1 or > MaxSlotsPerBooking)
            errors["slotCount"] = [$"Choose 1 to {MaxSlotsPerBooking} back-to-back slots."];
        return errors;
    }

    /// <summary>JSON dates without a zone are taken as UTC; timestamptz columns require UTC.</summary>
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
