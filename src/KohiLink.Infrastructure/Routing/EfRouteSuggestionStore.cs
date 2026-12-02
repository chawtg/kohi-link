using System.Data;
using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KohiLink.Infrastructure.Routing;

public sealed class EfRouteSuggestionStore(KohiLinkIdentityDbContext dbContext) : IRouteSuggestionStore
{
    public async Task<RouteSuggestionData> GetSuggestionDataAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        var pickups = await dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Items)
            .Where(booking =>
                booking.PickupDate == pickupDate && booking.Status == BookingStatus.Scheduled)
            .OrderBy(booking => booking.Reference)
            .ToArrayAsync(cancellationToken);

        var drivers = await (
            from shift in dbContext.DriverShifts.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on shift.DriverId equals user.Id
            join vehicle in dbContext.Vehicles.AsNoTracking() on shift.VehicleId equals vehicle.Id
            where shift.ShiftDate == pickupDate
                && vehicle.IsAvailable
                && !dbContext.Routes.Any(route =>
                    route.DriverId == shift.DriverId
                    && route.PickupDate == pickupDate
                    && route.Status == RouteStatus.Approved)
            orderby user.FullName
            select new RoutePlanningDriver(
                shift.DriverId,
                user.FullName,
                vehicle.Id,
                vehicle.Registration,
                vehicle.MaxLoadKg,
                vehicle.CargoVolumeM3,
                shift.StartTime,
                shift.EndTime))
            .ToArrayAsync(cancellationToken);

        return new(pickups, drivers);
    }

    public async Task SaveSuggestionAsync(
        DateOnly pickupDate,
        IReadOnlyList<Route> routes,
        RoutePlanningRun planningRun,
        IReadOnlyList<RoutePlanningUnassigned> unassigned,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var pickupIds = routes.SelectMany(route => route.Stops)
            .Select(stop => stop.BookingId)
            .Concat(unassigned.Select(item => item.BookingId))
            .Distinct()
            .ToArray();
        var currentPickups = await dbContext.Bookings
            .AsNoTracking()
            .Where(booking => pickupIds.Contains(booking.Id))
            .Select(booking => new { booking.Id, booking.PickupDate, booking.Status })
            .ToArrayAsync(cancellationToken);
        if (currentPickups.Length != pickupIds.Length
            || currentPickups.Any(booking =>
                booking.PickupDate != pickupDate || booking.Status != BookingStatus.Scheduled))
        {
            throw new RoutePlanningConflictException(
                "A pickup changed while routes were being planned. Reload and try again.");
        }

        var routeDriverIds = routes.Select(route => route.DriverId).Distinct().ToArray();
        var availableAssignments = await (
            from shift in dbContext.DriverShifts.AsNoTracking()
            join vehicle in dbContext.Vehicles.AsNoTracking() on shift.VehicleId equals vehicle.Id
            where routeDriverIds.Contains(shift.DriverId)
                && shift.ShiftDate == pickupDate
                && vehicle.IsAvailable
            select new { shift.DriverId, shift.VehicleId })
            .ToArrayAsync(cancellationToken);
        if (routes.Any(route =>
                !availableAssignments.Any(assignment =>
                    assignment.DriverId == route.DriverId
                    && assignment.VehicleId == route.VehicleId))
            || await dbContext.Routes.AnyAsync(route =>
                routeDriverIds.Contains(route.DriverId)
                && route.PickupDate == pickupDate
                && route.Status == RouteStatus.Approved,
                cancellationToken))
        {
            throw new RoutePlanningConflictException(
                "A driver or vehicle changed while routes were being planned. Reload and try again.");
        }

        var existingDrafts = await dbContext.Routes
            .Include(route => route.Stops)
            .Where(route => route.PickupDate == pickupDate && route.Status == RouteStatus.Draft)
            .ToArrayAsync(cancellationToken);
        dbContext.Routes.RemoveRange(existingDrafts);
        await dbContext.SaveChangesAsync(cancellationToken);

        planningRun.Complete(unassigned);
        await dbContext.Routes.AddRangeAsync(routes, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<RouteSuggestionEditData?> GetSuggestionForEditAsync(
        Guid planningRunId,
        CancellationToken cancellationToken)
    {
        var pickupDate = await dbContext.RoutePlanningRuns
            .AsNoTracking()
            .Where(run => run.Id == planningRunId
                && run.Status == RoutePlanningRunStatus.Completed)
            .Select(run => (DateOnly?)run.PickupDate)
            .SingleOrDefaultAsync(cancellationToken);
        if (!pickupDate.HasValue)
        {
            return null;
        }

        var latestRunId = await dbContext.RoutePlanningRuns
            .AsNoTracking()
            .Where(run =>
                run.PickupDate == pickupDate.Value
                && run.Status == RoutePlanningRunStatus.Completed)
            .OrderByDescending(run => run.CreatedAt)
            .ThenByDescending(run => run.Id)
            .Select(run => (Guid?)run.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (latestRunId != planningRunId)
        {
            return null;
        }

        var planningRun = await dbContext.RoutePlanningRuns
            .Include(run => run.Unassigned)
            .SingleAsync(run => run.Id == planningRunId, cancellationToken);
        var routes = await dbContext.Routes
            .Include(route => route.Stops)
            .Where(route =>
                route.PickupDate == pickupDate.Value && route.Status == RouteStatus.Draft)
            .ToArrayAsync(cancellationToken);
        var routeDriverIds = routes.Select(route => route.DriverId).Distinct().ToArray();
        var drivers = await (
            from shift in dbContext.DriverShifts.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on shift.DriverId equals user.Id
            join vehicle in dbContext.Vehicles.AsNoTracking() on shift.VehicleId equals vehicle.Id
            where routeDriverIds.Contains(shift.DriverId)
                && shift.ShiftDate == pickupDate.Value
                && vehicle.IsAvailable
            select new RoutePlanningDriver(
                shift.DriverId,
                user.FullName,
                vehicle.Id,
                vehicle.Registration,
                vehicle.MaxLoadKg,
                vehicle.CargoVolumeM3,
                shift.StartTime,
                shift.EndTime))
            .ToArrayAsync(cancellationToken);
        var bookingIds = routes.SelectMany(route => route.Stops)
            .Where(stop => stop.IsActive)
            .Select(stop => stop.BookingId)
            .Concat(planningRun.Unassigned.Select(item => item.BookingId))
            .Distinct()
            .ToArray();
        var pickups = await dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Items)
            .Where(booking => bookingIds.Contains(booking.Id))
            .ToArrayAsync(cancellationToken);

        if (routes.Any(route =>
                drivers.All(driver =>
                    driver.DriverId != route.DriverId || driver.VehicleId != route.VehicleId))
            || pickups.Length != bookingIds.Length
            || pickups.Any(booking =>
                booking.PickupDate != pickupDate.Value || booking.Status != BookingStatus.Scheduled))
        {
            throw new RoutePlanningConflictException(
                "The route suggestion changed. Reload and try again.");
        }

        return new(planningRun, routes, drivers, pickups);
    }

    public async Task SaveEditedSuggestionAsync(
        Guid previousPlanningRunId,
        RoutePlanningRun planningRun,
        IReadOnlyList<Route> changedRoutes,
        IReadOnlyList<Guid> removedRouteIds,
        IReadOnlyList<RoutePlanningUnassigned> unassigned,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var latestRunId = await dbContext.RoutePlanningRuns
            .Where(run =>
                run.PickupDate == planningRun.PickupDate
                && run.Status == RoutePlanningRunStatus.Completed)
            .OrderByDescending(run => run.CreatedAt)
            .ThenByDescending(run => run.Id)
            .Select(run => (Guid?)run.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (latestRunId != previousPlanningRunId)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new RoutePlanningConflictException(
                "The route suggestion changed. Reload and try again.");
        }

        var routeIds = changedRoutes.Select(route => route.Id)
            .Concat(removedRouteIds)
            .Distinct()
            .ToArray();
        var currentRoutes = await dbContext.Routes
            .Include(route => route.Stops)
            .Where(route => routeIds.Contains(route.Id))
            .ToArrayAsync(cancellationToken);
        if (currentRoutes.Length != routeIds.Length
            || currentRoutes.Any(route =>
                route.Status != RouteStatus.Draft
                || route.PickupDate != planningRun.PickupDate))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new RoutePlanningConflictException(
                "A route changed while it was being reviewed. Reload and try again.");
        }

        var changedBookingIds = changedRoutes.SelectMany(route => route.Stops)
            .Select(stop => stop.BookingId)
            .Concat(unassigned.Select(item => item.BookingId))
            .Distinct()
            .ToArray();
        var currentPickups = await dbContext.Bookings
            .AsNoTracking()
            .Where(booking => changedBookingIds.Contains(booking.Id))
            .Select(booking => new { booking.Id, booking.PickupDate, booking.Status })
            .ToArrayAsync(cancellationToken);
        if (currentPickups.Length != changedBookingIds.Length
            || currentPickups.Any(booking =>
                booking.PickupDate != planningRun.PickupDate
                || booking.Status != BookingStatus.Scheduled))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new RoutePlanningConflictException(
                "A pickup changed while the route was being reviewed. Reload and try again.");
        }

        await dbContext.RouteStops
            .Where(stop => routeIds.Contains(stop.RouteId))
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(
                    stop => stop.SequenceNumber,
                    stop => -stop.SequenceNumber),
                cancellationToken);
        foreach (var entry in dbContext.ChangeTracker.Entries<RouteStop>()
                     .Where(entry => routeIds.Contains(entry.Entity.RouteId)
                         && entry.State != EntityState.Added))
        {
            var sequence = entry.Property(stop => stop.SequenceNumber);
            sequence.OriginalValue = -sequence.OriginalValue;
            sequence.IsModified = true;
        }

        var routesToRemove = currentRoutes
            .Where(route => removedRouteIds.Contains(route.Id))
            .ToArray();
        dbContext.Routes.RemoveRange(routesToRemove);
        planningRun.Complete(unassigned);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new RoutePlanningConflictException(
                "A route or pickup changed while the route was being reviewed. Reload and try again.",
                exception);
        }
        catch (DbUpdateException exception) when (IsRouteEditConflict(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new RoutePlanningConflictException(
                "A route or pickup changed while the route was being reviewed. Reload and try again.",
                exception);
        }
    }

    public async Task<bool> TryStartPlanningRunAsync(
        RoutePlanningRun planningRun,
        int dailyRequestLimit,
        CancellationToken cancellationToken)
    {
        var utcDate = DateOnly.FromDateTime(planningRun.CreatedAt.UtcDateTime);
        var startOfDay = new DateTimeOffset(
            utcDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var endOfDay = startOfDay.AddDays(1);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var requestsToday = await dbContext.RoutePlanningRuns
            .CountAsync(run => run.CreatedAt >= startOfDay && run.CreatedAt < endOfDay, cancellationToken);
        if (requestsToday >= dailyRequestLimit)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await dbContext.RoutePlanningRuns.AddAsync(planningRun, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task FailPlanningRunAsync(
        RoutePlanningRun planningRun,
        CancellationToken cancellationToken)
    {
        if (planningRun.Status != RoutePlanningRunStatus.Failed)
        {
            throw new InvalidOperationException("Only a failed planning run can be saved as failed.");
        }

        var updated = await dbContext.RoutePlanningRuns
            .Where(run => run.Id == planningRun.Id && run.Status == RoutePlanningRunStatus.Running)
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(run => run.Status, RoutePlanningRunStatus.Failed),
                cancellationToken);
        if (updated != 1)
        {
            throw new RoutePlanningConflictException(
                "The route planning request changed before its failure could be recorded.");
        }
    }

    public async Task<CoordinatorRouteSuggestion?> GetLatestSuggestionAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        var planningRunId = await dbContext.RoutePlanningRuns
            .AsNoTracking()
            .Where(run =>
                run.PickupDate == pickupDate && run.Status == RoutePlanningRunStatus.Completed)
            .OrderByDescending(run => run.CreatedAt)
            .ThenByDescending(run => run.Id)
            .Select(run => (Guid?)run.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return planningRunId.HasValue
            ? await GetSuggestionAsync(planningRunId.Value, cancellationToken)
            : null;
    }

    public async Task<CoordinatorRouteSuggestion?> GetSuggestionAsync(
        Guid planningRunId,
        CancellationToken cancellationToken)
    {
        var planningRun = await dbContext.RoutePlanningRuns
            .AsNoTracking()
            .Include(run => run.Unassigned)
            .SingleOrDefaultAsync(
                run => run.Id == planningRunId && run.Status == RoutePlanningRunStatus.Completed,
                cancellationToken);
        if (planningRun is null)
        {
            return null;
        }

        var routes = await dbContext.Routes
            .AsNoTracking()
            .Include(route => route.Stops)
            .Where(route =>
                route.PickupDate == planningRun.PickupDate && route.Status == RouteStatus.Draft)
            .OrderBy(route => route.DriverId)
            .ToArrayAsync(cancellationToken);
        var routeViews = new List<ManualRouteView>(routes.Length);
        foreach (var route in routes)
        {
            routeViews.Add(await BuildViewAsync(route, cancellationToken));
        }

        var reasons = planningRun.Unassigned.ToDictionary(item => item.BookingId, item => item.Reason);
        var unassignedIds = reasons.Keys.ToArray();
        var unassignedBookings = await dbContext.Bookings
            .AsNoTracking()
            .Where(booking => unassignedIds.Contains(booking.Id))
            .Select(booking => new { booking.Id, booking.Reference })
            .ToArrayAsync(cancellationToken);
        var unassigned = unassignedBookings
            .Select(booking => new UnassignedPickup(
                booking.Id,
                booking.Reference,
                reasons[booking.Id]))
            .ToArray();

        return new(
            planningRun.Id,
            planningRun.PickupDate,
            planningRun.CreatedAt,
            routeViews,
            unassigned);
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

    private static bool IsRouteEditConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_route_stops_RouteId_SequenceNumber"
                or "IX_route_stops_BookingId_Active"
        };
}
