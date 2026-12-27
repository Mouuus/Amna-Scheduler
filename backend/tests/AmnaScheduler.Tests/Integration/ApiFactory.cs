using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using AmnaScheduler.Api.Auth;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using AmnaScheduler.Api.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace AmnaScheduler.Tests.Integration;

/// <summary>
/// Runs the real API against a throwaway PostgreSQL database (the docker-compose one by default,
/// or AMNA_TEST_DB). Every day is open 10:00–14:00 Cairo time, and "now" is
/// Friday 1 Jan 2027 08:00 Cairo, so the first bookable day is Saturday 2 Jan.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset StartTime = new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);
    public const string TestPassword = "testpass123";

    private readonly string _connectionString =
        (Environment.GetEnvironmentVariable("AMNA_TEST_DB")
            ?? "Host=127.0.0.1;Port=5432;Username=amna;Password=amna_dev_only;Timeout=30")
        + $";Database=amna_test_{Guid.NewGuid():N}";

    private int _userCounter;

    public FakeTimeProvider Clock { get; } = new(StartTime);
    public CapturingEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("RateLimits:PublicPerMinute", "100000");
        builder.UseSetting("RateLimits:BookingPerMinute", "100000");
        builder.UseSetting("RateLimits:AuthPerMinute", "100000");
        builder.UseSetting("Encryption:NotesKey", Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IAppEmailSender>(Emails);
            services.AddSingleton<IGoogleTokenValidator, FakeGoogleValidator>();
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        db.WeeklyAvailability.AddRange(Enum.GetValues<DayOfWeek>().Select(d =>
            new WeeklyAvailability { DayOfWeek = d, StartTime = new(10, 0), EndTime = new(14, 0) }));
        await db.SaveChangesAsync();
    }

    public new async Task DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }
        await base.DisposeAsync();
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Creates a confirmed account directly (skipping the email step).</summary>
    public async Task<string> CreateUserAsync(string role = Roles.Client, string? email = null)
    {
        email ??= $"user{Interlocked.Increment(ref _userCounter)}@example.test";
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "Test User" };
        var result = await users.CreateAsync(user, TestPassword);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Code)));
        await users.AddToRoleAsync(user, role);
        return email;
    }

    /// <summary>An HttpClient that is signed in (cookie) as a new account with the given role.</summary>
    public async Task<HttpClient> SignedInClientAsync(string role = Roles.Client)
    {
        var email = await CreateUserAsync(role);
        var http = CreateClient();
        var response = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TestPassword));
        response.EnsureSuccessStatusCode();
        return http;
    }
}

public record SentEmail(string To, string Subject, string Html)
{
    /// <summary>Pulls userId and code out of the confirmation/reset link.</summary>
    public (int UserId, string Code) LinkParameters()
    {
        var match = Regex.Match(Html, @"userId=(\d+)&amp;code=([A-Za-z0-9_\-]+)");
        if (!match.Success) throw new InvalidOperationException("No link in email.");
        return (int.Parse(match.Groups[1].Value), match.Groups[2].Value);
    }
}

public class CapturingEmailSender : IAppEmailSender
{
    public ConcurrentQueue<SentEmail> Sent { get; } = new();

    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct)
    {
        Sent.Enqueue(new SentEmail(to, subject, htmlBody));
        return Task.CompletedTask;
    }

    public SentEmail LastTo(string to) => Sent.Last(e => e.To == to);
}

/// <summary>Accepts tokens of the form "valid:{email}:{subject}" or "unverified:{email}:{subject}".</summary>
public class FakeGoogleValidator : IGoogleTokenValidator
{
    public bool IsConfigured => true;

    public Task<GoogleIdentity?> ValidateAsync(string idToken)
    {
        var parts = idToken.Split(':');
        GoogleIdentity? identity = parts is [var kind, var email, var subject] && kind is "valid" or "unverified"
            ? new GoogleIdentity(subject, email, kind == "valid", "Google User")
            : null;
        return Task.FromResult(identity);
    }
}
