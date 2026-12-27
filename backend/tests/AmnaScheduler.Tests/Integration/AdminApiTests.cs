using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AmnaScheduler.Api.Admin;
using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Tests.Integration;

/// <summary>Shared helpers for admin tests.</summary>
internal static class AdminTestHelpers
{
    // Cairo is UTC+2 in January.
    public static DateTime CairoUtc(int day, int hour) => new(2027, 1, day, hour - 2, 0, 0, DateTimeKind.Utc);
    public static string Date(int day) => new DateOnly(2027, 1, day).ToString("yyyy-MM-dd");

    private static int _phone;
    public static string NewPhone() => $"0102{Interlocked.Increment(ref _phone):D7}";

    public static async Task<PublicBookingDto> BookAsync(ApiFactory factory, DateTime startUtc, int slotCount = 1, string? note = null)
    {
        var client = await factory.SignedInClientAsync();
        var response = await client.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(startUtc, "Admin Test Client", NewPhone(), note, "ar", true, slotCount));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PublicBookingDto>())!;
    }

    public static async Task<AdminBookingDto> FindAsync(HttpClient admin, int day, string manageToken)
    {
        var list = await admin.GetFromJsonAsync<List<AdminBookingDto>>($"/api/admin/bookings?from={Date(day)}&to={Date(day)}");
        return list!.Single(b => b.ManageToken == manageToken);
    }

    public static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}

[Trait("Category", "Integration")]
public class AdminApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/admin/summary")]
    [InlineData("/api/admin/bookings?from=2027-01-02&to=2027-01-03")]
    [InlineData("/api/admin/availability")]
    [InlineData("/api/admin/settings")]
    [InlineData("/api/admin/clients")]
    public async Task Admin_routes_are_closed_to_everyone_else(string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        var client = await factory.SignedInClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Admin_sees_bookings_for_a_day_with_client_details()
    {
        var booked = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(4, 11), slotCount: 2, note: "First time");
        var admin = await factory.SignedInClientAsync(Roles.Admin);

        var b = await AdminTestHelpers.FindAsync(admin, 4, booked.ManageToken);
        Assert.Equal("Admin Test Client", b.ClientName);
        Assert.Equal(new TimeOnly(11, 0), b.LocalStart);
        Assert.Equal(new TimeOnly(13, 0), b.LocalEnd);
        Assert.Equal(500m, b.PriceEgp);
        Assert.Equal("First time", b.ClientNote);
        Assert.Equal("Unpaid", b.PaymentStatus);
        Assert.EndsWith("@example.test", b.Email);

        var other = await admin.GetFromJsonAsync<List<AdminBookingDto>>(
            $"/api/admin/bookings?from={AdminTestHelpers.Date(5)}&to={AdminTestHelpers.Date(5)}");
        Assert.DoesNotContain(other!, x => x.ManageToken == booked.ManageToken);
    }

    [Fact]
    public async Task Bad_range_or_status_filter_is_rejected()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/admin/bookings?from=2027-01-05&to=2027-01-04")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/admin/bookings?from=2027-01-01&to=2027-06-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/admin/bookings?from=2027-01-01&to=2027-01-02&status=7")).StatusCode);
    }

    [Fact]
    public async Task Marking_paid_records_the_time_and_can_be_undone()
    {
        var booked = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(6, 10));
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var id = (await AdminTestHelpers.FindAsync(admin, 6, booked.ManageToken)).Id;

        var paid = await (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/payment", new SetPaymentRequest("Paid")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Equal("Paid", paid!.PaymentStatus);
        Assert.NotNull(paid.PaidAt);

        var undone = await (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/payment", new SetPaymentRequest("Unpaid")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Null(undone!.PaidAt);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/payment", new SetPaymentRequest("Free"))).StatusCode);
    }

    [Fact]
    public async Task Session_cannot_be_marked_done_before_it_starts()
    {
        var booked = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(7, 10));
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var id = (await AdminTestHelpers.FindAsync(admin, 7, booked.ManageToken)).Id;

        foreach (var status in new[] { "Completed", "NoShow" })
        {
            var response = await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/status", new SetStatusRequest(status));
            Assert.Equal("not_started", await AdminTestHelpers.ProblemCodeAsync(response));
        }
    }

    [Fact]
    public async Task Admin_can_cancel_and_restore_a_booking()
    {
        var booked = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(8, 12));
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var id = (await AdminTestHelpers.FindAsync(admin, 8, booked.ManageToken)).Id;

        var cancelled = await (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/status", new SetStatusRequest("Cancelled")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.NotNull(cancelled.CancelledAt);

        var restored = await (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/status", new SetStatusRequest("Confirmed")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Equal("Confirmed", restored!.Status);
        Assert.Null(restored.CancelledAt);
    }

    [Fact]
    public async Task Restoring_fails_if_someone_took_the_time_meanwhile()
    {
        var first = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(9, 10));
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var id = (await AdminTestHelpers.FindAsync(admin, 9, first.ManageToken)).Id;
        await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/status", new SetStatusRequest("Cancelled"));
        await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(9, 10));

        var response = await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/status", new SetStatusRequest("Confirmed"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("slot_unavailable", await AdminTestHelpers.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Private_note_is_encrypted_in_the_database()
    {
        var booked = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(10, 13));
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var id = (await AdminTestHelpers.FindAsync(admin, 10, booked.ManageToken)).Id;

        var saved = await (await admin.PutAsJsonAsync($"/api/admin/bookings/{id}/note", new SetNoteRequest("  Talked about work stress  ")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Equal("Talked about work stress", saved!.AdminNote);

        await factory.WithDbAsync(async db =>
        {
            var stored = await db.Bookings.Where(b => b.Id == id).Select(b => b.AdminNote).SingleAsync();
            Assert.StartsWith("v1:", stored);
            Assert.DoesNotContain("stress", stored);
        });

        // The client never sees it.
        var client = await factory.CreateClient().GetStringAsync("/api/public/info");
        Assert.DoesNotContain("stress", client);

        var cleared = await (await admin.PutAsJsonAsync($"/api/admin/bookings/{id}/note", new SetNoteRequest("")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Null(cleared!.AdminNote);

        var tooLong = await admin.PutAsJsonAsync($"/api/admin/bookings/{id}/note", new SetNoteRequest(new string('x', 2001)));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Unknown_booking_returns_not_found()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var response = await admin.PostAsJsonAsync("/api/admin/bookings/999999/payment", new SetPaymentRequest("Paid"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Summary_counts_unpaid_sessions_and_money_owed()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var before = await admin.GetFromJsonAsync<AdminSummaryDto>("/api/admin/summary");

        await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(11, 10), slotCount: 2);
        var after = await admin.GetFromJsonAsync<AdminSummaryDto>("/api/admin/summary");

        Assert.Equal(before!.UnpaidCount + 1, after!.UnpaidCount);
        Assert.Equal(before.UnpaidTotalEgp + 500m, after.UnpaidTotalEgp);
    }

    [Fact]
    public async Task Clients_list_can_be_searched_by_phone()
    {
        var booked = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(12, 11));
        var admin = await factory.SignedInClientAsync(Roles.Admin);

        var all = await admin.GetFromJsonAsync<List<AdminClientDto>>("/api/admin/clients");
        Assert.Contains(all!, c => c.Phone == booked.Phone);
        // Clients who have had sessions come before those who haven't.
        var withSessions = all!.TakeWhile(c => c.LastSessionUtc != null).Count();
        Assert.All(all!.Skip(withSessions), c => Assert.Null(c.LastSessionUtc));

        var found = await admin.GetFromJsonAsync<List<AdminClientDto>>($"/api/admin/clients?search={booked.Phone}");
        var client = Assert.Single(found!);
        Assert.True(client.HasAccount);
        Assert.Equal(1, client.UpcomingBookings);
        Assert.Equal(1, client.UnpaidBookings);
    }
}

/// <summary>Changes the schedule and settings, so it gets its own database.</summary>
[Trait("Category", "Integration")]
public class AdminAvailabilityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The API writes enums (like weekdays) as names.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private record SlotItem(TimeOnly LocalStart);
    private record SlotDay(DateOnly Date, List<SlotItem> Slots);

    private async Task<List<TimeOnly>> OpenTimesAsync(int day)
    {
        var date = AdminTestHelpers.Date(day);
        var days = await factory.CreateClient().GetFromJsonAsync<List<SlotDay>>($"/api/slots?from={date}&to={date}");
        return days!.SelectMany(d => d.Slots).Select(s => s.LocalStart).ToList();
    }

    [Fact]
    public async Task Schedule_settings_and_days_off_drive_the_open_slots()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);

        // Weekly hours: Sundays 17:00–20:00 only. 3 Jan 2027 is a Sunday, 4 Jan a Monday.
        var weekly = await admin.PutAsJsonAsync("/api/admin/availability/weekly",
            new[] { new WeeklyRuleDto(DayOfWeek.Sunday, new(17, 0), new(20, 0)) }, Json);
        Assert.Equal(HttpStatusCode.OK, weekly.StatusCode);
        Assert.Equal([new(17, 0), new(18, 0), new(19, 0)], await OpenTimesAsync(3));
        Assert.Empty(await OpenTimesAsync(4));

        // Extra hours on Monday 4 Jan.
        var extra = await admin.PostAsJsonAsync("/api/admin/availability/overrides",
            new CreateOverrideRequest(new DateOnly(2027, 1, 4), "Extra", new(9, 0), new(11, 0), "Holiday cover"));
        Assert.Equal(HttpStatusCode.OK, extra.StatusCode);
        Assert.Equal([new(9, 0), new(10, 0)], await OpenTimesAsync(4));

        // Block Sunday 3 Jan from 18:00.
        var block = await (await admin.PostAsJsonAsync("/api/admin/availability/overrides",
            new CreateOverrideRequest(new DateOnly(2027, 1, 3), "Blocked", new(18, 0), new(20, 0), null)))
            .Content.ReadFromJsonAsync<OverrideDto>();
        Assert.Equal([new(17, 0)], await OpenTimesAsync(3));

        var availability = await admin.GetFromJsonAsync<AvailabilityDto>("/api/admin/availability", Json);
        Assert.Single(availability!.Weekly);
        Assert.Equal(2, availability.Overrides.Count);

        // Removing the block opens the evening again.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/availability/overrides/{block!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/admin/availability/overrides/{block.Id}")).StatusCode);
        Assert.Equal(3, (await OpenTimesAsync(3)).Count);

        // Settings: 90-minute sessions starting every 90 minutes and a new price.
        var settings = (await admin.GetFromJsonAsync<SettingsDto>("/api/admin/settings"))!;
        var updated = await admin.PutAsJsonAsync("/api/admin/settings",
            settings with { SessionMinutes = 90, StartIntervalMinutes = 90, SessionPriceEgp = 300, WhatsAppNumber = "+20 100 640 1392" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var saved = (await updated.Content.ReadFromJsonAsync<SettingsDto>())!;
        Assert.Equal("01006401392", saved.WhatsAppNumber);
        Assert.Equal("Africa/Cairo", saved.TimeZone);
        Assert.Equal([new(17, 0), new(18, 30)], await OpenTimesAsync(3));

        var info = await factory.CreateClient().GetStringAsync("/api/public/info");
        Assert.Contains("\"sessionPriceEgp\":300", info);
    }

    [Theory]
    [InlineData("10:00", "09:00")]
    [InlineData("00:00", "00:00")]
    public async Task Weekly_range_must_end_after_it_starts(string start, string end)
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var response = await admin.PutAsJsonAsync("/api/admin/availability/weekly",
            new[] { new WeeklyRuleDto(DayOfWeek.Monday, TimeOnly.Parse(start), TimeOnly.Parse(end)) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Overlapping_weekly_ranges_are_rejected()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var response = await admin.PutAsJsonAsync("/api/admin/availability/weekly", new[]
        {
            new WeeklyRuleDto(DayOfWeek.Tuesday, new(10, 0), new(14, 0)),
            new WeeklyRuleDto(DayOfWeek.Tuesday, new(13, 0), new(16, 0)),
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Extra_hours_need_times()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var response = await admin.PostAsJsonAsync("/api/admin/availability/overrides",
            new CreateOverrideRequest(new DateOnly(2027, 2, 1), "Extra", null, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_settings_are_rejected()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var settings = (await admin.GetFromJsonAsync<SettingsDto>("/api/admin/settings"))!;
        var response = await admin.PutAsJsonAsync("/api/admin/settings", settings with { SessionMinutes = 5, CallNumber = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("sessionMinutes", body);
        Assert.Contains("callNumber", body);
    }
}

/// <summary>Moves the clock past a session, so it gets its own database.</summary>
[Trait("Category", "Integration")]
public class AdminSessionOutcomeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task After_the_session_the_admin_marks_it_done_or_no_show()
    {
        var done = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(2, 10));
        var missed = await AdminTestHelpers.BookAsync(factory, AdminTestHelpers.CairoUtc(2, 11));
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var doneId = (await AdminTestHelpers.FindAsync(admin, 2, done.ManageToken)).Id;
        var missedId = (await AdminTestHelpers.FindAsync(admin, 2, missed.ManageToken)).Id;

        factory.Clock.Advance(TimeSpan.FromDays(2));

        var completed = await (await admin.PostAsJsonAsync($"/api/admin/bookings/{doneId}/status", new SetStatusRequest("Completed")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Equal("Completed", completed!.Status);
        var noShow = await (await admin.PostAsJsonAsync($"/api/admin/bookings/{missedId}/status", new SetStatusRequest("NoShow")))
            .Content.ReadFromJsonAsync<AdminBookingDto>();
        Assert.Equal("NoShow", noShow!.Status);

        // A completed but unpaid session still counts as money owed.
        var summary = await admin.GetFromJsonAsync<AdminSummaryDto>("/api/admin/summary");
        Assert.Equal(1, summary!.UnpaidCount);
    }
}
