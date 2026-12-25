using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AmnaScheduler.Api.Bookings;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Tests.Integration;

/// <summary>Moves the clock forward, so it gets its own API instance and database.</summary>
[Trait("Category", "Integration")]
public class ChangeWindowTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await factory.SignedInClientAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    // Sunday 3 Jan 2027, 10:00 Cairo.
    private static readonly DateTime SessionStartUtc = new(2027, 1, 3, 8, 0, 0, DateTimeKind.Utc);

    private async Task<PublicBookingDto> BookAsync(DateTime startUtc)
    {
        var response = await _http.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(startUtc, "Test Client", "01012345678", null, "en", true));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PublicBookingDto>())!;
    }

    [Fact]
    public async Task Cutoff_and_session_start_close_the_change_window()
    {
        var sessionBooking = await BookAsync(SessionStartUtc);
        var laterBooking = await BookAsync(SessionStartUtc.AddHours(1));

        // With a 24h cutoff, a booking 47h away can still change, but not once inside 24h.
        await factory.WithDbAsync(async db =>
            await db.Settings.ExecuteUpdateAsync(s => s.SetProperty(x => x.CancellationCutoffHours, 24)));
        Assert.True((await _http.GetFromJsonAsync<PublicBookingDto>($"/api/bookings/manage/{sessionBooking.ManageToken}"))!.CanCancel);

        factory.Clock.SetUtcNow(new DateTimeOffset(SessionStartUtc.AddHours(-23)));
        await AssertWindowClosedAsync(sessionBooking.ManageToken);

        // Back to "cancel any time": allowed right up to the start, never after.
        await factory.WithDbAsync(async db =>
            await db.Settings.ExecuteUpdateAsync(s => s.SetProperty(x => x.CancellationCutoffHours, 0)));
        factory.Clock.SetUtcNow(new DateTimeOffset(SessionStartUtc.AddMinutes(5)));
        await AssertWindowClosedAsync(sessionBooking.ManageToken);

        var cancelLater = await _http.PostAsync($"/api/bookings/manage/{laterBooking.ManageToken}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelLater.StatusCode);
    }

    private async Task AssertWindowClosedAsync(string token)
    {
        var response = await _http.PostAsync($"/api/bookings/manage/{token}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("change_window_closed", doc.RootElement.GetProperty("code").GetString());
    }
}
