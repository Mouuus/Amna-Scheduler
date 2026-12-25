using AmnaScheduler.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Data;

public static class Seeder
{
    /// <summary>
    /// Creates the coach's admin login from configuration (SeedAdmin:Email / Password / Name)
    /// if it doesn't exist yet. Runs in every environment; in production pass the values as
    /// environment variables for the first start, then remove them.
    /// </summary>
    public static async Task SeedAdminAsync(IServiceProvider services, IConfiguration config)
    {
        var email = config["SeedAdmin:Email"];
        var password = config["SeedAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(email) is not null) return;

        var admin = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = config["SeedAdmin:Name"] ?? "Admin",
            CreatedAt = DateTime.UtcNow,
        };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not create admin: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(admin, Roles.Admin);
    }

    /// <summary>Development only: applies migrations and adds sample weekly hours.</summary>
    public static async Task SeedDevelopmentAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        if (!await db.WeeklyAvailability.AnyAsync())
        {
            // Sample hours so the booking page has something to show; edit from the admin portal.
            db.WeeklyAvailability.AddRange(
                new WeeklyAvailability { DayOfWeek = DayOfWeek.Sunday, StartTime = new(10, 0), EndTime = new(14, 0) },
                new WeeklyAvailability { DayOfWeek = DayOfWeek.Tuesday, StartTime = new(17, 0), EndTime = new(21, 0) },
                new WeeklyAvailability { DayOfWeek = DayOfWeek.Thursday, StartTime = new(17, 0), EndTime = new(21, 0) });
            await db.SaveChangesAsync();
        }
    }
}
