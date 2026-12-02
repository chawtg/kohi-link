using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Fleet;
using KohiLink.Domain.Routing;

namespace KohiLink.Infrastructure.Identity;

public sealed class KohiLinkIdentityDbContext(DbContextOptions<KohiLinkIdentityDbContext> options)
    : IdentityDbContext<KohiLinkIdentityUser>(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<BookingItem> BookingItems => Set<BookingItem>();
    public DbSet<BookingStatusHistory> BookingStatusHistory => Set<BookingStatusHistory>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<DriverShift> DriverShifts => Set<DriverShift>();
    public DbSet<Route> Routes => Set<Route>();
    public DbSet<RouteStop> RouteStops => Set<RouteStop>();
    public DbSet<RoutePlanningRun> RoutePlanningRuns => Set<RoutePlanningRun>();
    public DbSet<RoutePlanningUnassigned> RoutePlanningUnassigned => Set<RoutePlanningUnassigned>();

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
            entity.Property(booking => booking.FailureReason).HasConversion<string>().HasMaxLength(40);
            entity.Property(booking => booking.FailureNote).HasMaxLength(200);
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

        builder.Entity<Route>(entity =>
        {
            entity.ToTable("routes");
            entity.HasKey(route => route.Id);
            entity.HasIndex(route => new { route.DriverId, route.PickupDate })
                .IsUnique()
                .HasDatabaseName("IX_routes_DriverId_PickupDate");
            entity.HasOne<KohiLinkIdentityUser>()
                .WithMany()
                .HasForeignKey(route => route.DriverId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Vehicle>()
                .WithMany()
                .HasForeignKey(route => route.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(route => route.DriverId).HasMaxLength(450).IsRequired();
            entity.Property(route => route.PickupDate).IsRequired();
            entity.Property(route => route.VehicleId).IsRequired();
            entity.Property(route => route.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(route => route.CreatedAt).IsRequired();
            entity.Property(route => route.PlannedDepartureAt);
            entity.Property(route => route.TotalTravelTimeSeconds);
            entity.Property(route => route.TotalWaitingTimeSeconds);
            entity.HasMany(route => route.Stops)
                .WithOne()
                .HasForeignKey(stop => stop.RouteId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(route => route.Stops).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        builder.Entity<RouteStop>(entity =>
        {
            entity.ToTable("route_stops");
            entity.HasKey(stop => stop.Id);
            entity.HasIndex(stop => new { stop.RouteId, stop.SequenceNumber })
                .IsUnique()
                .HasDatabaseName("IX_route_stops_RouteId_SequenceNumber");
            entity.HasIndex(stop => stop.BookingId)
                .IsUnique()
                .HasFilter("\"IsActive\" = TRUE")
                .HasDatabaseName("IX_route_stops_BookingId_Active");
            entity.HasOne<Booking>()
                .WithMany()
                .HasForeignKey(stop => stop.BookingId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(stop => stop.RouteId).IsRequired();
            entity.Property(stop => stop.BookingId).IsRequired();
            entity.Property(stop => stop.SequenceNumber).IsRequired();
            entity.Property(stop => stop.IsActive).IsRequired();
            entity.Property(stop => stop.ArrivedAt).IsConcurrencyToken();
            entity.Property(stop => stop.PlannedArrivalAt);
            entity.Property(stop => stop.WaitingTimeSeconds);
        });

        builder.Entity<RoutePlanningRun>(entity =>
        {
            entity.ToTable("planning_runs");
            entity.HasKey(run => run.Id);
            entity.HasIndex(run => new { run.PickupDate, run.CreatedAt });
            entity.Property(run => run.PickupDate).IsRequired();
            entity.Property(run => run.CreatedAt).IsRequired();
            entity.Property(run => run.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasIndex(run => run.CreatedAt);
            entity.HasMany(run => run.Unassigned)
                .WithOne()
                .HasForeignKey(item => item.PlanningRunId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(run => run.Unassigned).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        builder.Entity<RoutePlanningUnassigned>(entity =>
        {
            entity.ToTable("planning_run_unassigned");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.PlanningRunId, item.BookingId }).IsUnique();
            entity.HasOne<Booking>()
                .WithMany()
                .HasForeignKey(item => item.BookingId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.Reason).HasMaxLength(100).IsRequired();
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
