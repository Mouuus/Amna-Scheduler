using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using Microsoft.AspNetCore.Hosting;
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

    private readonly string _connectionString =
        (Environment.GetEnvironmentVariable("AMNA_TEST_DB")
            ?? "Host=localhost;Port=5432;Username=amna;Password=amna_dev_only")
        + $";Database=amna_test_{Guid.NewGuid():N}";

    public FakeTimeProvider Clock { get; } = new(StartTime);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("RateLimits:PublicPerMinute", "100000");
        builder.UseSetting("RateLimits:BookingPerMinute", "100000");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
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
}
