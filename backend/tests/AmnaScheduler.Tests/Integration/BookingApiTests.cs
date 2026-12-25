using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AmnaScheduler.Api.Bookings;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Tests.Integration;

[Trait("Category", "Integration")]
public class BookingApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    // Each test runs as its own freshly signed-in client account.
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await factory.SignedInClientAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private record SlotItem(TimeOnly LocalStart, DateTime StartUtc, DateTime EndUtc);
    private record SlotDay(DateOnly Date, List<SlotItem> Slots);

    // Cairo is UTC+2 in January. Each test uses its own day so they don't interfere.
    private static DateTime CairoUtc(int day, int hour) => new(2027, 1, day, hour - 2, 0, 0, DateTimeKind.Utc);

    // A fresh phone number per booking unless a test is about the same client.
    private static int _phoneCounter;
    private static string NewPhone() => $"0101{Interlocked.Increment(ref _phoneCounter):D7}";

    private static CreateBookingRequest Request(DateTime startUtc, string? phone = null, int slotCount = 1) =>
        new(startUtc, "Test Client", phone ?? NewPhone(), "First session", "ar", Consent: true, slotCount);

    private async Task<PublicBookingDto> BookAsync(DateTime startUtc, string? phone = null, int slotCount = 1)
    {
        var response = await _http.PostAsJsonAsync("/api/bookings", Request(startUtc, phone, slotCount));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PublicBookingDto>())!;
    }

    private async Task<List<TimeOnly>> OpenTimesAsync(int day)
    {
        var date = new DateOnly(2027, 1, day).ToString("yyyy-MM-dd");
        var days = await _http.GetFromJsonAsync<List<SlotDay>>($"/api/slots?from={date}&to={date}");
        return days!.SelectMany(d => d.Slots).Select(s => s.LocalStart).ToList();
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    [Fact]
    public async Task Booking_an_open_slot_confirms_it_and_hides_it()
    {
        var booking = await BookAsync(CairoUtc(3, 10));

        Assert.Equal("Confirmed", booking.Status);
        Assert.Equal("Unpaid", booking.PaymentStatus);
        Assert.Equal(new TimeOnly(10, 0), booking.LocalStart);
        Assert.Equal(250m, booking.PriceEgp);
        Assert.Equal("01006401392", booking.CallNumber);
        Assert.Equal("01065684824", booking.VodafoneCashNumber);
        Assert.True(booking.CanCancel);
        Assert.True(booking.ManageToken.Length >= 40);
        Assert.DoesNotContain(new TimeOnly(10, 0), await OpenTimesAsync(3));
    }

    [Fact]
    public async Task Time_that_is_not_an_open_slot_is_rejected()
    {
        var response = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(3, 10).AddMinutes(30)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("slot_unavailable", await ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Concurrent_requests_for_one_slot_produce_exactly_one_booking()
    {
        var start = CairoUtc(4, 11);
        var clients = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => factory.SignedInClientAsync()));
        var responses = await Task.WhenAll(clients.Select((http, i) =>
            http.PostAsJsonAsync("/api/bookings", Request(start, $"0101234{i:D4}"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        await factory.WithDbAsync(async db =>
            Assert.Equal(1, await db.Bookings.CountAsync(b => b.StartUtc == start)));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("01312345678")]
    [InlineData("")]
    public async Task Invalid_phone_is_rejected(string phone)
    {
        var response = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(3, 12), phone));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Booking_without_consent_is_rejected()
    {
        var response = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(3, 12)) with { Consent = false });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task International_phone_format_is_normalized()
    {
        var booking = await BookAsync(CairoUtc(3, 13), phone: "+20 115 555 1234");
        Assert.Equal("01155551234", booking.Phone);
    }

    [Fact]
    public async Task Cancelling_frees_the_slot_and_cannot_be_repeated()
    {
        var booking = await BookAsync(CairoUtc(5, 10));

        var cancel = await _http.PostAsync($"/api/bookings/manage/{booking.ManageToken}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal("Cancelled", (await cancel.Content.ReadFromJsonAsync<PublicBookingDto>())!.Status);
        Assert.Contains(new TimeOnly(10, 0), await OpenTimesAsync(5));

        var again = await _http.PostAsync($"/api/bookings/manage/{booking.ManageToken}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("not_active", await ProblemCodeAsync(again));
    }

    [Fact]
    public async Task A_cancelled_slot_can_be_booked_again()
    {
        var first = await BookAsync(CairoUtc(5, 12));
        await _http.PostAsync($"/api/bookings/manage/{first.ManageToken}/cancel", null);

        var second = await BookAsync(CairoUtc(5, 12), phone: "01099998888");
        Assert.Equal("Confirmed", second.Status);
    }

    [Fact]
    public async Task Rescheduling_moves_the_booking()
    {
        var booking = await BookAsync(CairoUtc(6, 10));

        var response = await _http.PostAsJsonAsync(
            $"/api/bookings/manage/{booking.ManageToken}/reschedule", new RescheduleRequest(CairoUtc(6, 12)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var moved = (await response.Content.ReadFromJsonAsync<PublicBookingDto>())!;

        Assert.Equal(new TimeOnly(12, 0), moved.LocalStart);
        var open = await OpenTimesAsync(6);
        Assert.Contains(new TimeOnly(10, 0), open);
        Assert.DoesNotContain(new TimeOnly(12, 0), open);
    }

    [Fact]
    public async Task Rescheduling_to_a_taken_slot_is_rejected()
    {
        var mine = await BookAsync(CairoUtc(7, 10));
        await BookAsync(CairoUtc(7, 11), phone: "01088887777");

        var response = await _http.PostAsJsonAsync(
            $"/api/bookings/manage/{mine.ManageToken}/reschedule", new RescheduleRequest(CairoUtc(7, 11)));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("slot_unavailable", await ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Client_can_record_their_payment_reference()
    {
        var booking = await BookAsync(CairoUtc(9, 10));

        var response = await _http.PostAsJsonAsync(
            $"/api/bookings/manage/{booking.ManageToken}/payment-reference", new PaymentReferenceRequest("01011112222"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("01011112222", (await response.Content.ReadFromJsonAsync<PublicBookingDto>())!.PaymentReference);
    }

    [Fact]
    public async Task Two_back_to_back_slots_make_one_two_hour_booking()
    {
        var booking = await BookAsync(CairoUtc(11, 10), slotCount: 2);

        Assert.Equal(2, booking.SlotCount);
        Assert.Equal(new TimeOnly(12, 0), booking.LocalEnd);
        Assert.Equal(500m, booking.PriceEgp);
        var open = await OpenTimesAsync(11);
        Assert.DoesNotContain(new TimeOnly(10, 0), open);
        Assert.DoesNotContain(new TimeOnly(11, 0), open);
        Assert.Contains(new TimeOnly(12, 0), open);
    }

    [Fact]
    public async Task Two_slots_need_the_next_slot_free_too()
    {
        await BookAsync(CairoUtc(12, 11));

        var response = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(12, 10), slotCount: 2));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("slot_unavailable", await ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Two_slots_cannot_run_past_the_end_of_the_day()
    {
        // 13:00 is the last slot (hours end at 14:00), so 13:00 + 2 hours doesn't fit.
        var response = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(12, 13), slotCount: 2));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Only_one_or_two_slots_per_booking(int slotCount)
    {
        var response = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(13, 10), slotCount: slotCount));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Client_cannot_hold_more_than_two_upcoming_hours()
    {
        var phone = NewPhone();
        await BookAsync(CairoUtc(14, 10), phone);
        await BookAsync(CairoUtc(15, 10), phone);

        var third = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(16, 10), phone));
        Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
        Assert.Equal("limit_reached", await ProblemCodeAsync(third));
    }

    [Fact]
    public async Task Two_hour_booking_uses_the_whole_allowance_until_cancelled()
    {
        var phone = NewPhone();
        var twoHours = await BookAsync(CairoUtc(17, 10), phone, slotCount: 2);

        var blocked = await _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(18, 10), phone));
        Assert.Equal("limit_reached", await ProblemCodeAsync(blocked));

        await _http.PostAsync($"/api/bookings/manage/{twoHours.ManageToken}/cancel", null);
        await BookAsync(CairoUtc(18, 10), phone);
    }

    [Fact]
    public async Task Limit_holds_under_parallel_requests_from_one_client()
    {
        var phone = NewPhone();
        var responses = await Task.WhenAll(new[] { 19, 20, 21, 22, 23 }.Select(day =>
            _http.PostAsJsonAsync("/api/bookings", Request(CairoUtc(day, 12), phone))));

        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Rescheduling_a_two_hour_booking_moves_both_hours()
    {
        var booking = await BookAsync(CairoUtc(24, 10), slotCount: 2);

        // 11:00–13:00 overlaps its own current time, which is fine.
        var response = await _http.PostAsJsonAsync(
            $"/api/bookings/manage/{booking.ManageToken}/reschedule", new RescheduleRequest(CairoUtc(24, 11)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var moved = (await response.Content.ReadFromJsonAsync<PublicBookingDto>())!;
        Assert.Equal(new TimeOnly(11, 0), moved.LocalStart);
        Assert.Equal(new TimeOnly(13, 0), moved.LocalEnd);
        Assert.Equal([new TimeOnly(10, 0), new TimeOnly(13, 0)], await OpenTimesAsync(24));

        // 13:00 has only one hour left in the day.
        var tooLate = await _http.PostAsJsonAsync(
            $"/api/bookings/manage/{booking.ManageToken}/reschedule", new RescheduleRequest(CairoUtc(24, 13)));
        Assert.Equal(HttpStatusCode.Conflict, tooLate.StatusCode);
    }

    [Fact]
    public async Task Unknown_token_returns_not_found()
    {
        var response = await _http.GetAsync("/api/bookings/manage/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Returning_client_is_matched_by_phone()
    {
        await BookAsync(CairoUtc(10, 10), phone: "01277776666");
        await BookAsync(CairoUtc(10, 11), phone: "01277776666");

        await factory.WithDbAsync(async db =>
            Assert.Equal(1, await db.Clients.CountAsync(c => c.Phone == "01277776666")));
    }
}
