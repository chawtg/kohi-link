using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Fleet;

namespace KohiLink.Infrastructure.Identity;

public sealed class KohiLinkIdentityDbContext(DbContextOptions<KohiLinkIdentityDbContext> options)
    : IdentityDbContext<KohiLinkIdentityUser>(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<BookingItem> BookingItems => Set<BookingItem>();
    public DbSet<BookingStatusHistory> BookingStatusHistory => Set<BookingStatusHistory>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<DriverShift> DriverShifts => Set<DriverShift>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Booking>(entity =>
        {
            entity.ToTable("bookings");
            entity.HasKey(booking => booking.Id);
            entity.HasIndex(booking => booking.Reference).IsUnique();
            entity.HasIndex(booking => booking.CustomerId);
            entity.HasIndex(booking => new { booking.PickupDate, booking.Status });
            entity.HasIndex(booking => booking.Suburb);
            entity.HasOne<KohiLinkIdentityUser>()
                .WithMany()
                .HasForeignKey(booking => booking.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(booking => booking.Reference).HasMaxLength(16).IsRequired();
            entity.Property(booking => booking.CustomerId).HasMaxLength(450).IsRequired();
            entity.Property(booking => booking.Address).HasMaxLength(500).IsRequired();
            entity.Property(booking => booking.AccessNotes).HasMaxLength(1000);
            entity.Property(booking => booking.Suburb).HasMaxLength(100).IsRequired();
            entity.Property(booking => booking.Slot).HasMaxLength(20).IsRequired();
            entity.Property(booking => booking.ContactNumber).HasMaxLength(50).IsRequired();
            entity.Property(booking => booking.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(booking => booking.RowVersion).IsConcurrencyToken();
            entity.Property(booking => booking.CreatedAt).IsRequired();
            entity.HasMany(booking => booking.Items)
                .WithOne()
                .HasForeignKey(item => item.BookingId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(booking => booking.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        builder.Entity<BookingItem>(entity =>
        {
            entity.ToTable("booking_items");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.SizePreset).HasMaxLength(20).IsRequired();
            entity.Property(item => item.WeightKg).HasPrecision(5, 2).IsRequired();
            entity.Property(item => item.LengthCm).IsRequired();
            entity.Property(item => item.WidthCm).IsRequired();
            entity.Property(item => item.HeightCm).IsRequired();
        });

        builder.Entity<BookingStatusHistory>(entity =>
        {
            entity.ToTable("booking_status_history");
            entity.HasKey(history => history.Id);
            entity.HasIndex(history => new { history.BookingId, history.ChangedAt });
            entity.HasOne<Booking>()
                .WithMany()
                .HasForeignKey(history => history.BookingId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<KohiLinkIdentityUser>()
                .WithMany()
                .HasForeignKey(history => history.ChangedById)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(history => history.FromStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(history => history.ToStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(history => history.ChangedById).HasMaxLength(450).IsRequired();
            entity.Property(history => history.ChangedAt).IsRequired();
            entity.Property(history => history.Note).HasMaxLength(500);
        });

        builder.Entity<Vehicle>(entity =>
        {
            entity.ToTable("vehicles", table =>
            {
                table.HasCheckConstraint("CK_vehicles_MaxLoadKg_Positive", "\"MaxLoadKg\" > 0");
                table.HasCheckConstraint(
                    "CK_vehicles_CargoVolumeM3_Positive",
                    "\"CargoVolumeM3\" > 0");
            });
            entity.HasKey(vehicle => vehicle.Id);
            entity.HasIndex(vehicle => vehicle.Registration).IsUnique();
            entity.Property(vehicle => vehicle.Registration).HasMaxLength(20).IsRequired();
            entity.Property(vehicle => vehicle.MaxLoadKg).IsRequired();
            entity.Property(vehicle => vehicle.CargoVolumeM3).IsRequired();
            entity.Property(vehicle => vehicle.IsAvailable).IsRequired();
        });

        builder.Entity<DriverShift>(entity =>
        {
            entity.ToTable("driver_shifts", table =>
                table.HasCheckConstraint(
                    "CK_driver_shifts_EndAfterStart",
                    "\"EndTime\" > \"StartTime\""));
            entity.HasKey(shift => shift.Id);
            entity.HasIndex(shift => new { shift.DriverId, shift.ShiftDate })
                .IsUnique()
                .HasDatabaseName("IX_driver_shifts_DriverId_ShiftDate");
            entity.HasIndex(shift => new { shift.VehicleId, shift.ShiftDate })
                .IsUnique()
                .HasDatabaseName("IX_driver_shifts_VehicleId_ShiftDate");
            entity.HasOne<KohiLinkIdentityUser>()
                .WithMany()
                .HasForeignKey(shift => shift.DriverId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Vehicle>()
                .WithMany()
                .HasForeignKey(shift => shift.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(shift => shift.DriverId).HasMaxLength(450).IsRequired();
            entity.Property(shift => shift.ShiftDate).IsRequired();
            entity.Property(shift => shift.StartTime).IsRequired();
            entity.Property(shift => shift.EndTime).IsRequired();
            entity.Property(shift => shift.VehicleId).IsRequired();
        });

        builder.Entity<KohiLinkIdentityUser>()
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique()
            .HasDatabaseName("EmailIndex");

        builder.Entity<IdentityRole>().HasData(new IdentityRole
        {
            Id = "customer-role",
            Name = IdentityRoles.Customer,
            NormalizedName = "CUSTOMER",
            ConcurrencyStamp = "customer-role"
        });
    }
}
