using KohiLink.Application.Routing;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KohiLink.Infrastructure.Routing;

public sealed class EfManualRouteStore(KohiLinkIdentityDbContext dbContext) : IManualRouteStore
{
    private const string DriverDateIndexName = "IX_routes_DriverId_PickupDate";
    private const string ActiveBookingIndexName = "IX_route_stops_BookingId_Active";

    public async Task<IReadOnlyList<Booking>> ListScheduledPickupsAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        await dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Items)
            .Where(booking =>
                booking.PickupDate == pickupDate && booking.Status == BookingStatus.Scheduled)
            .OrderBy(booking => booking.Reference)
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<ManualRouteDriverOption>> ListWorkingDriversAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        await (
            from shift in dbContext.DriverShifts.AsNoTracking()
            join driver in dbContext.Users on shift.DriverId equals driver.Id
            join vehicle in dbContext.Vehicles on shift.VehicleId equals vehicle.Id
            where shift.ShiftDate == pickupDate && vehicle.IsAvailable
            orderby driver.FullName
            select new ManualRouteDriverOption(
                shift.DriverId,
                driver.FullName,
                vehicle.Id,
                vehicle.Registration,
                vehicle.MaxLoadKg,
                vehicle.CargoVolumeM3))
        .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<ManualRouteView>> ListRoutesForDateAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        var routes = await dbContext.Routes
            .AsNoTracking()
            .Include(route => route.Stops)
            .Where(route => route.PickupDate == pickupDate && route.Status == RouteStatus.Approved)
            .OrderBy(route => route.DriverId)
            .ToArrayAsync(cancellationToken);
        var views = new List<ManualRouteView>(routes.Length);
        foreach (var route in routes)
        {
            views.Add(await BuildViewAsync(route, cancellationToken));
        }

        return views;
    }

    public async Task<ManualRouteView?> GetDriverRouteAsync(
        string driverId,
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        var route = await dbContext.Routes
            .AsNoTracking()
            .Include(item => item.Stops)
            .SingleOrDefaultAsync(
                item => item.DriverId == driverId
                    && item.PickupDate == pickupDate
                    && item.Status == RouteStatus.Approved,
                cancellationToken);
        return route is null ? null : await BuildViewAsync(route, cancellationToken);
    }

    public async Task<ManualRouteAssignmentData> GetAssignmentDataAsync(
        string driverId,
        DateOnly pickupDate,
        IReadOnlyCollection<Guid> bookingIds,
        CancellationToken cancellationToken)
    {
        var shift = await dbContext.DriverShifts.SingleOrDefaultAsync(
            item => item.DriverId == driverId && item.ShiftDate == pickupDate,
            cancellationToken);
        var vehicle = shift is null
            ? null
            : await dbContext.Vehicles.SingleOrDefaultAsync(
                item => item.Id == shift.VehicleId && item.IsAvailable,
                cancellationToken);
        var existingRoute = await dbContext.Routes
            .Include(route => route.Stops)
            .SingleOrDefaultAsync(
                route => route.DriverId == driverId && route.PickupDate == pickupDate,
                cancellationToken);
        var selectedBookings = await dbContext.Bookings
            .Include(booking => booking.Items)
            .Where(booking => bookingIds.Contains(booking.Id))
            .ToArrayAsync(cancellationToken);

        var existingBookingIds = existingRoute?.Stops
            .Where(stop => stop.IsActive)
            .Select(stop => stop.BookingId)
            .ToArray() ?? [];
        var existingBookings = existingBookingIds.Length == 0
            ? []
            : await dbContext.Bookings
                .AsNoTracking()
                .Include(booking => booking.Items)
                .Where(booking => existingBookingIds.Contains(booking.Id))
                .ToArrayAsync(cancellationToken);

        return new(shift, vehicle, existingRoute, selectedBookings, existingBookings);
    }

    public Task<Route?> FindRouteForUpdateAsync(Guid routeId, CancellationToken cancellationToken) =>
        dbContext.Routes
            .Include(route => route.Stops)
            .SingleOrDefaultAsync(route => route.Id == routeId, cancellationToken);

    public async Task SaveAssignmentAsync(
        Route route,
        IReadOnlyList<BookingStatusHistory> history,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (dbContext.Entry(route).State == EntityState.Detached)
        {
            await dbContext.Routes.AddAsync(route, cancellationToken);
        }

        await dbContext.RouteStops.AddRangeAsync(
            route.Stops.Where(stop => dbContext.Entry(stop).State == EntityState.Detached),
            cancellationToken);
        await dbContext.BookingStatusHistory.AddRangeAsync(history, cancellationToken);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BookingConcurrencyException(
                "A pickup was changed by someone else. Reload and try again.",
                exception);
        }
        catch (DbUpdateException exception) when (IsAssignmentConflict(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ManualRouteConcurrencyException(
                "This route or one of its pickups was changed by someone else. Reload and try again.",
                exception);
        }
    }

    public async Task SaveRouteAsync(Route route, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var orderedStops = route.Stops.OrderBy(stop => stop.SequenceNumber).ToArray();
            var currentSequences = await dbContext.RouteStops
                .Where(stop => stop.RouteId == route.Id)
                .Select(stop => stop.SequenceNumber)
                .ToArrayAsync(cancellationToken);
            if (currentSequences.Length != orderedStops.Length)
            {
                throw new DbUpdateConcurrencyException(
                    "This route was changed by someone else. Reload and try again.");
            }

            var sequenceOffset = checked(
                Math.Max(currentSequences.Max(), orderedStops.Length)
                - currentSequences.Min()
                + 1);
            var stopsMovedToTemporarySequences = await dbContext.RouteStops
                .Where(stop => stop.RouteId == route.Id)
                .ExecuteUpdateAsync(
                    updates => updates.SetProperty(
                        stop => stop.SequenceNumber,
                        stop => stop.SequenceNumber + sequenceOffset),
                    cancellationToken);
            if (stopsMovedToTemporarySequences != orderedStops.Length)
            {
                throw new DbUpdateConcurrencyException(
                    "This route was changed by someone else. Reload and try again.");
            }

            foreach (var stop in orderedStops)
            {
                var updatedStops = await dbContext.RouteStops
                    .Where(existing => existing.RouteId == route.Id
                        && existing.BookingId == stop.BookingId)
                    .ExecuteUpdateAsync(
                        updates => updates.SetProperty(
                            existing => existing.SequenceNumber,
                            stop.SequenceNumber),
                        cancellationToken);
                if (updatedStops != 1)
                {
                    throw new DbUpdateConcurrencyException(
                        "This route was changed by someone else. Reload and try again.");
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ManualRouteConcurrencyException(
                "This route was changed by someone else. Reload and try again.",
                exception);
        }
    }

    public async Task<RouteApprovalData?> GetRouteApprovalDataAsync(
        Guid routeId,
        CancellationToken cancellationToken)
    {
        var route = await dbContext.Routes
            .Include(item => item.Stops)
            .SingleOrDefaultAsync(item => item.Id == routeId, cancellationToken);
        if (route is null)
        {
            return null;
        }

        var vehicle = await dbContext.Vehicles.SingleOrDefaultAsync(
            item => item.Id == route.VehicleId,
            cancellationToken);
        if (vehicle is null)
        {
            return null;
        }

        var bookingIds = route.Stops.Select(stop => stop.BookingId).ToArray();
        var pickups = await dbContext.Bookings
            .Include(booking => booking.Items)
            .Where(booking => bookingIds.Contains(booking.Id))
            .ToArrayAsync(cancellationToken);
        return new(route, vehicle, pickups);
    }

    public async Task SaveApprovedRouteAsync(
        Route route,
        IReadOnlyList<BookingStatusHistory> history,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.BookingStatusHistory.AddRangeAsync(history, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BookingConcurrencyException(
                "A pickup was changed by someone else. Reload and try again.",
                exception);
        }
    }

    public async Task<DriverStopUpdateData?> GetDriverStopForUpdateAsync(
        string driverId,
        DateOnly pickupDate,
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var route = await dbContext.Routes
            .Include(item => item.Stops)
            .SingleOrDefaultAsync(
                item => item.DriverId == driverId
                    && item.PickupDate == pickupDate
                    && item.Status == RouteStatus.Approved,
                cancellationToken);
        var stop = route?.Stops.SingleOrDefault(
            item => item.BookingId == bookingId && item.IsActive);
        if (stop is null)
        {
            return null;
        }

        var booking = await dbContext.Bookings.SingleOrDefaultAsync(
            item => item.Id == bookingId,
            cancellationToken);
        return booking is null ? null : new(stop, booking);
    }

    public async Task SaveDriverStopAsync(
        DriverStopUpdateData data,
        BookingStatusHistory? history,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (history is not null)
        {
            await dbContext.BookingStatusHistory.AddAsync(history, cancellationToken);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ManualRouteConcurrencyException(
                "This stop was changed by someone else. Reload and try again.",
                exception);
        }
    }

    private async Task<ManualRouteView> BuildViewAsync(
        Route route,
        CancellationToken cancellationToken)
    {
        var driverName = await dbContext.Users
            .Where(user => user.Id == route.DriverId)
            .Select(user => user.FullName)
            .SingleAsync(cancellationToken);
        var vehicle = await dbContext.Vehicles
            .SingleAsync(item => item.Id == route.VehicleId, cancellationToken);
        var bookingIds = route.Stops
            .Where(stop => stop.IsActive)
            .Select(stop => stop.BookingId)
            .ToArray();
        var bookings = await dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Items)
            .Where(booking => bookingIds.Contains(booking.Id))
            .ToDictionaryAsync(booking => booking.Id, cancellationToken);
        var stops = route.Stops
            .Where(stop => stop.IsActive)
            .OrderBy(stop => stop.SequenceNumber)
            .Select(stop =>
            {
                var booking = bookings[stop.BookingId];
                return new ManualRouteStop(
                    booking.Id,
                    booking.Reference,
                    booking.Address,
                    booking.AccessNotes,
                    booking.Suburb,
                    booking.Slot,
                    BookingStatusNames.Format(booking.Status),
                    stop.SequenceNumber,
                    booking.Latitude,
                    booking.Longitude,
                    stop.ArrivedAt,
                    stop.PlannedArrivalAt,
                    stop.WaitingTimeSeconds,
                    booking.FailureReason is { } reason
                        ? PickupFailureReasonNames.Format(reason)
                        : null,
                    booking.FailureNote,
                    booking.Items.Select(item =>
                        new ManualRouteItem(item.SizePreset, item.WeightKg)).ToArray());
            })
            .ToArray();
        return new(
            route.Id,
            route.DriverId,
            driverName,
            route.PickupDate,
            route.VehicleId,
            vehicle.Registration,
            route.Status.ToString(),
            route.PlannedDepartureAt,
            route.TotalTravelTimeSeconds,
            route.TotalWaitingTimeSeconds,
            stops,
            bookings.Values.Sum(booking =>
                booking.Items.Sum(item => item.WeightKg)),
            bookings.Values.Sum(PickupMetrics.GetVolumeM3),
            vehicle.MaxLoadKg,
            vehicle.CargoVolumeM3);
    }

    private static bool IsAssignmentConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: DriverDateIndexName or ActiveBookingIndexName
        };
}

public sealed class ManualRouteConcurrencyException : Exception
{
    public ManualRouteConcurrencyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}