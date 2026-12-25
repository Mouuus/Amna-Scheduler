using AmnaScheduler.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<int>, int>(options)
{
    public DbSet<Settings> Settings => Set<Settings>();
    public DbSet<WeeklyAvailability> WeeklyAvailability => Set<WeeklyAvailability>();
    public DbSet<AvailabilityOverride> AvailabilityOverrides => Set<AvailabilityOverride>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b); // Identity tables

        b.Entity<AppUser>(e => e.Property(x => x.FullName).HasMaxLength(200));
        b.Entity<IdentityRole<int>>().HasData(
            new IdentityRole<int> { Id = 1, Name = Domain.Roles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "5b0e4d7c-admin" },
            new IdentityRole<int> { Id = 2, Name = Domain.Roles.Client, NormalizedName = "CLIENT", ConcurrencyStamp = "8c1f2a9e-client" });

        b.Entity<Settings>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.SessionPriceEgp).HasPrecision(10, 2);
            e.Property(x => x.VodafoneCashNumber).HasMaxLength(20);
            e.Property(x => x.CallNumber).HasMaxLength(20);
            e.Property(x => x.WhatsAppNumber).HasMaxLength(20);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.HasData(new Settings
            {
                Id = Domain.Settings.SingletonId,
                VodafoneCashNumber = "01065684824",
                CallNumber = "01006401392",
            });
        });

        b.Entity<WeeklyAvailability>(e => e.HasIndex(x => x.DayOfWeek));

        b.Entity<AvailabilityOverride>(e =>
        {
            e.HasIndex(x => x.Date);
            e.Property(x => x.Note).HasMaxLength(500);
        });

        b.Entity<Client>(e =>
        {
            e.HasIndex(x => x.Phone);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne(u => u.Client).HasForeignKey<Client>(x => x.UserId);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(200);
        });

        b.Entity<Booking>(e =>
        {
            // The database is the final guard against double booking: two active
            // bookings can never share a start time, even under concurrent requests.
            e.HasIndex(x => x.StartUtc)
                .IsUnique()
                .HasFilter($"\"Status\" <> {(int)BookingStatus.Cancelled}");
            e.HasIndex(x => x.ManageToken).IsUnique();
            e.Property(x => x.ManageToken).HasMaxLength(64);
            e.Property(x => x.PaymentReference).HasMaxLength(100);
            e.Property(x => x.ClientNote).HasMaxLength(1000);
            e.HasOne(x => x.Client).WithMany(c => c.Bookings).HasForeignKey(x => x.ClientId);
        });
    }
}
