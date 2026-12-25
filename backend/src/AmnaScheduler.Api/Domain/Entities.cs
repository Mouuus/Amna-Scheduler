using Microsoft.AspNetCore.Identity;

namespace AmnaScheduler.Api.Domain;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Client = "Client";
}

/// <summary>A login: the coach (Admin) or a client. Passwords, lockout and external logins come from Identity.</summary>
public class AppUser : IdentityUser<int>
{
    public string FullName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public Client? Client { get; set; }
}

/// <summary>Single-row table (Id = 1) holding everything the coach can configure.</summary>
public class Settings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public int SessionMinutes { get; set; } = 60;
    public int StartIntervalMinutes { get; set; } = 60;
    public int BufferMinutes { get; set; }
    public int MinNoticeHours { get; set; } = 12;
    public int MaxDaysAhead { get; set; } = 30;
    public int CancellationCutoffHours { get; set; }
    public int ReminderHoursBefore { get; set; } = 24;

    /// <summary>Most upcoming session slots one client (by phone) may hold at once.</summary>
    public int MaxUpcomingSlotsPerClient { get; set; } = 2;
    public decimal SessionPriceEgp { get; set; } = 250;
    public string VodafoneCashNumber { get; set; } = "";
    public string CallNumber { get; set; } = "";
    public string WhatsAppNumber { get; set; } = "";
    public string TimeZone { get; set; } = "Africa/Cairo";
}

public class WeeklyAvailability
{
    public int Id { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}

public enum OverrideType
{
    Blocked = 0,
    Extra = 1
}

public class AvailabilityOverride
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public OverrideType Type { get; set; }

    /// <summary>Null start/end on a Blocked override means the whole day is off.</summary>
    public TimeOnly? StartTime { get; set; }
    public TimeOnly? EndTime { get; set; }
    public string? Note { get; set; }
}

public enum AppLanguage
{
    Ar = 0,
    En = 1
}

/// <summary>The booking profile of a client account.</summary>
public class Client
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public required string FullName { get; set; }

    /// <summary>Empty until a Google sign-in client adds it before their first booking.</summary>
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public AppLanguage PreferredLanguage { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<Booking> Bookings { get; set; } = [];
}

public enum BookingStatus
{
    Confirmed = 0,
    Cancelled = 1,
    Completed = 2,
    NoShow = 3
}

public enum PaymentStatus
{
    Unpaid = 0,
    Paid = 1,
    Refunded = 2
}

public class Booking
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }

    /// <summary>Number of back-to-back slots this booking covers (1 or 2).</summary>
    public int SlotCount { get; set; } = 1;
    public BookingStatus Status { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public string? PaymentReference { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? ClientNote { get; set; }

    /// <summary>Private to the coach. Encrypted at rest (added with the admin portal in phase 3).</summary>
    public string? AdminNote { get; set; }
    public required string ManageToken { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    public AppLanguage Language { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
}
