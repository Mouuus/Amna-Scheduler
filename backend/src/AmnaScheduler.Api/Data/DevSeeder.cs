using AmnaScheduler.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Data;

/// <summary>
/// Development-only setup: applies migrations, creates the admin login from
/// configuration (SeedAdmin section) and a sample weekly schedule.
/// </summary>
public static class DevSeeder
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var email = config["SeedAdmin:Email"];
        var password = config["SeedAdmin:Password"];
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password)
            && !await db.AdminUsers.AnyAsync(a => a.Email == email))
        {
            var admin = new AdminUser { Email = email, Name = config["SeedAdmin:Name"] ?? "Admin" };
            admin.PasswordHash = new PasswordHasher<AdminUser>().HashPassword(admin, password);
            db.AdminUsers.Add(admin);
        }

        if (!await db.WeeklyAvailability.AnyAsync())
        {
            // Sample hours so the booking page has something to show; edit from the admin portal.
            db.WeeklyAvailability.AddRange(
                new WeeklyAvailability { DayOfWeek = DayOfWeek.Sunday, StartTime = new(10, 0), EndTime = new(14, 0) },
                new WeeklyAvailability { DayOfWeek = DayOfWeek.Tuesday, StartTime = new(17, 0), EndTime = new(21, 0) },
                new WeeklyAvailability { DayOfWeek = DayOfWeek.Thursday, StartTime = new(17, 0), EndTime = new(21, 0) });
        }

        await db.SaveChangesAsync();
    }
}
