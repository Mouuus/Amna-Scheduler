using AmnaScheduler.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();
    public DbSet<Settings> Settings => Set<Settings>();
    public DbSet<WeeklyAvailability> WeeklyAvailability => Set<WeeklyAvailability>();
    public DbSet<AvailabilityOverride> AvailabilityOverrides => Set<AvailabilityOverride>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AdminUser>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Name).HasMaxLength(200);
        });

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
