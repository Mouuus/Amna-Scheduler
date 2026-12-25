using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AmnaScheduler.Api.Auth;
using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Domain;

namespace AmnaScheduler.Tests.Integration;

[Trait("Category", "Integration")]
public class AuthApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static int _counter;
    private static string NewEmail() => $"auth{Interlocked.Increment(ref _counter)}@example.test";

    // Cairo is UTC+2 in January.
    private static DateTime CairoUtc(int day, int hour) => new(2027, 1, day, hour - 2, 0, 0, DateTimeKind.Utc);

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static RegisterRequest Registration(string email, string password = "goodpass1") =>
        new("Mona Ali", email, "01012345678", password, "en");

    [Fact]
    public async Task Registration_requires_email_confirmation_before_login()
    {
        var http = factory.CreateClient();
        var email = NewEmail();

        var register = await http.PostAsJsonAsync("/api/auth/register", Registration(email));
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var early = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "goodpass1"));
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);
        Assert.Equal("email_not_confirmed", await ProblemCodeAsync(early));

        var sent = factory.Emails.LastTo(email);
        Assert.Contains("Confirm", sent.Subject);
        var (userId, code) = sent.LinkParameters();

        var confirm = await http.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequest(userId, code));
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        // Confirming signs the user in.
        var me = await http.GetFromJsonAsync<MeDto>("/api/auth/me");
        Assert.Equal(email, me!.Email);
        Assert.Equal("01012345678", me.Phone);
        Assert.Equal("en", me.Language);
        Assert.Equal([Roles.Client], me.Roles);
        Assert.True(me.HasPassword);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected()
    {
        var email = await factory.CreateUserAsync();
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", Registration(email));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_taken", await ProblemCodeAsync(response));
    }

    [Theory]
    [InlineData("short1")]
    [InlineData("nodigitshere")]
    public async Task Weak_password_is_rejected(string password)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", Registration(NewEmail(), password));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("weak_password", await ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Bad_confirmation_link_is_rejected()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequest(1, "bogus"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_link", await ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Wrong_password_is_rejected_and_five_failures_lock_the_account()
    {
        var email = await factory.CreateUserAsync();
        var http = factory.CreateClient();

        for (var i = 0; i < 4; i++)
        {
            var wrong = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrongpass1"));
            Assert.Equal("invalid_credentials", await ProblemCodeAsync(wrong));
        }
        var fifth = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrongpass1"));
        Assert.Equal("locked_out", await ProblemCodeAsync(fifth));

        // Even the right password is refused while locked.
        var right = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, ApiFactory.TestPassword));
        Assert.Equal(HttpStatusCode.Locked, right.StatusCode);
    }

    [Fact]
    public async Task Unknown_email_gets_the_same_answer_as_a_wrong_password()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(NewEmail(), "whatever1"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_credentials", await ProblemCodeAsync(response));
    }

    [Fact]
    public async Task Password_can_be_reset_by_email()
    {
        var email = await factory.CreateUserAsync();
        var http = factory.CreateClient();

        var forgot = await http.PostAsJsonAsync("/api/auth/forgot-password", new EmailRequest(email, "ar"));
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        var sent = factory.Emails.LastTo(email);
        Assert.Contains("كلمة المرور", sent.Subject);
        var (userId, code) = sent.LinkParameters();

        var reset = await http.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(userId, code, "brandnew22"));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        var oldLogin = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, ApiFactory.TestPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        var newLogin = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "brandnew22"));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);

        // A reset link works only once.
        var again = await http.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(userId, code, "another33"));
        Assert.Equal("invalid_link", await ProblemCodeAsync(again));
    }

    [Fact]
    public async Task Forgot_password_for_unknown_email_reveals_nothing()
    {
        var before = factory.Emails.Sent.Count;
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/forgot-password", new EmailRequest(NewEmail(), null));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(before, factory.Emails.Sent.Count);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var http = await factory.SignedInClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/auth/me")).StatusCode);

        await http.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Google_sign_in_creates_a_client_account_once()
    {
        var email = NewEmail();
        var http = factory.CreateClient();

        var first = await http.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest($"valid:{email}:sub-{email}"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var me = (await first.Content.ReadFromJsonAsync<MeDto>())!;
        Assert.Equal([Roles.Client], me.Roles);
        Assert.False(me.HasPassword);
        Assert.Equal("", me.Phone); // asked for before the first booking

        var again = await factory.CreateClient().PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest($"valid:{email}:sub-{email}"));
        Assert.Equal(me.Id, (await again.Content.ReadFromJsonAsync<MeDto>())!.Id);
    }

    [Fact]
    public async Task Google_sign_in_rejects_bad_or_unverified_tokens()
    {
        var http = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("garbage"))).StatusCode);
        var unverified = await http.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest($"unverified:{NewEmail()}:x"));
        Assert.Equal("invalid_google_token", await ProblemCodeAsync(unverified));
    }

    [Fact]
    public async Task Google_takes_over_an_unconfirmed_signup_and_drops_its_password()
    {
        // Someone signs up with an address they don't own and never confirms it...
        var email = NewEmail();
        await factory.CreateClient().PostAsJsonAsync("/api/auth/register", Registration(email, "attacker99"));

        // ...then the real owner signs in with Google.
        var google = await factory.CreateClient().PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest($"valid:{email}:owner"));
        Assert.False((await google.Content.ReadFromJsonAsync<MeDto>())!.HasPassword);

        var attacker = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "attacker99"));
        Assert.Equal(HttpStatusCode.Unauthorized, attacker.StatusCode);
    }

    [Fact]
    public async Task Profile_can_be_updated()
    {
        var http = await factory.SignedInClientAsync();
        var response = await http.PutAsJsonAsync("/api/auth/me/profile", new UpdateProfileRequest("Sara Hassan", "+20 122 333 4444", "ar"));
        var me = (await response.Content.ReadFromJsonAsync<MeDto>())!;
        Assert.Equal("Sara Hassan", me.FullName);
        Assert.Equal("01223334444", me.Phone);

        var invalid = await http.PutAsJsonAsync("/api/auth/me/profile", new UpdateProfileRequest("Sara", "123", "ar"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Booking_requires_sign_in()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(CairoUtc(3, 10), "Anon", "01012345678", null, "ar", true));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/bookings/mine")).StatusCode);
    }

    [Fact]
    public async Task Clients_see_only_their_own_bookings_and_the_admin_sees_all()
    {
        var owner = await factory.SignedInClientAsync();
        var created = await owner.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(CairoUtc(5, 10), "Owner", "01055556666", null, "ar", true));
        var booking = (await created.Content.ReadFromJsonAsync<PublicBookingDto>())!;

        var mine = await owner.GetFromJsonAsync<List<PublicBookingDto>>("/api/bookings/mine");
        Assert.Contains(mine!, b => b.ManageToken == booking.ManageToken);

        // Another client can't see or cancel it, even with the token.
        var stranger = await factory.SignedInClientAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/bookings/manage/{booking.ManageToken}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/bookings/manage/{booking.ManageToken}/cancel", null)).StatusCode);
        Assert.Empty((await stranger.GetFromJsonAsync<List<PublicBookingDto>>("/api/bookings/mine"))!);

        // The coach can.
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/bookings/manage/{booking.ManageToken}")).StatusCode);
    }

    [Fact]
    public async Task Admin_account_cannot_book_as_a_client()
    {
        var admin = await factory.SignedInClientAsync(Roles.Admin);
        var response = await admin.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(CairoUtc(6, 10), "Admin", "01012345678", null, "ar", true));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
