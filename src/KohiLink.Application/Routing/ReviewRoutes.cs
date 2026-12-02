using System.Globalization;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;

namespace KohiLink.Application.Routing;

public sealed record ApproveRouteCommand(Guid RouteId, string CoordinatorId);

public enum ApproveRouteStatus
{
    Approved,
    NotFound,
    Conflict,
    InvalidPickups,
    OverCapacity
}

public sealed record ApproveRouteResult(
    ApproveRouteStatus Status,
    IReadOnlyDictionary<string, string[]>? Errors = null);

public sealed class ApproveRouteHandler(
    IManualRouteStore store,
    IBookingStatusNotificationService notifications,
    TimeProvider timeProvider)
{
    public async Task<ApproveRouteResult> HandleAsync(
        ApproveRouteCommand command,
        CancellationToken cancellationToken)
    {
        if (command.RouteId == Guid.Empty || string.IsNullOrWhiteSpace(command.CoordinatorId))
        {
            return Failure(ApproveRouteStatus.InvalidPickups, "routeId", "A route and coordinator are required.");
        }

        var data = await store.GetRouteApprovalDataAsync(command.RouteId, cancellationToken);
        if (data is null)
        {
            return new(ApproveRouteStatus.NotFound);
        }

        if (data.Route.Status != RouteStatus.Draft)
        {
            return Failure(
                ApproveRouteStatus.Conflict,
                "routeId",
                "Only a suggested draft route can be approved.");
        }

        var bookingIds = data.Route.Stops.Select(stop => stop.BookingId).ToHashSet();
        if (bookingIds.Count == 0
            || data.Pickups.Count != bookingIds.Count
            || data.Pickups.Any(booking =>
                !bookingIds.Contains(booking.Id)
                || booking.Status != BookingStatus.Scheduled
                || booking.PickupDate != data.Route.PickupDate))
        {
            return Failure(
                ApproveRouteStatus.InvalidPickups,
                "routeId",
                "All route stops must still be Scheduled pickups for this date.");
        }

        var totalWeightKg = data.Pickups.Sum(booking =>
            booking.Items.Sum(item => item.WeightKg));
        var totalVolumeM3 = data.Pickups.Sum(PickupMetrics.GetVolumeM3);
        var weightOverKg = Math.Max(0m, totalWeightKg - data.Vehicle.MaxLoadKg);
        var volumeOverM3 = Math.Max(0m, totalVolumeM3 - data.Vehicle.CargoVolumeM3);
        if (weightOverKg > 0 || volumeOverM3 > 0)
        {
            var message =
                $"Vehicle capacity exceeded by {weightOverKg.ToString("0.##", CultureInfo.InvariantCulture)} kg "
                + $"and {volumeOverM3.ToString("0.######", CultureInfo.InvariantCulture)} m³.";
            return Failure(ApproveRouteStatus.OverCapacity, "routeId", message);
        }

        var approvedAt = timeProvider.GetUtcNow();
        var history = data.Pickups.Select(booking =>
        {
            var previousStatus = booking.Status;
            booking.ChangeStatus(BookingStatus.Assigned);
            return new BookingStatusHistory(
                booking.Id,
                previousStatus,
                BookingStatus.Assigned,
                command.CoordinatorId,
                approvedAt);
        }).ToArray();
        data.Route.Approve();
        await store.SaveApprovedRouteAsync(data.Route, history, cancellationToken);
        foreach (var booking in data.Pickups)
        {
            await notifications.NotifyAsync(booking, cancellationToken);
        }

        return new(ApproveRouteStatus.Approved);
    }

    private static ApproveRouteResult Failure(
        ApproveRouteStatus status,
        string field,
        string message) =>
        new(status, new Dictionary<string, string[]> { [field] = [message] });
}

public sealed record MoveSuggestedStopCommand(
    Guid PlanningRunId,
    Guid BookingId,
    Guid? SourceRouteId,
    Guid TargetRouteId);

public enum MoveSuggestedStopStatus
{
    Moved,
    NotFound,
    InvalidMove
}

public sealed record MoveSuggestedStopResult(
    MoveSuggestedStopStatus Status,
    CoordinatorRouteSuggestion? Suggestion = null);

public sealed class MoveSuggestedStopHandler(
    IRouteSuggestionStore store,
    IRoutePlanner planner,
    BookingRules bookingRules,
    RoutePlanningRules planningRules,
    TimeProvider timeProvider)
{
    private static readonly TimeZoneInfo AucklandTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

    public async Task<MoveSuggestedStopResult> HandleAsync(
        MoveSuggestedStopCommand command,
        CancellationToken cancellationToken)
    {
        if (command.PlanningRunId == Guid.Empty
            || command.BookingId == Guid.Empty
            || command.TargetRouteId == Guid.Empty
            || command.SourceRouteId == command.TargetRouteId)
        {
            return new(MoveSuggestedStopStatus.InvalidMove);
        }

        var data = await store.GetSuggestionForEditAsync(command.PlanningRunId, cancellationToken);
        if (data is null)
        {
            return new(MoveSuggestedStopStatus.NotFound);
        }

        var target = data.Routes.SingleOrDefault(route => route.Id == command.TargetRouteId);
        var source = command.SourceRouteId.HasValue
            ? data.Routes.SingleOrDefault(route => route.Id == command.SourceRouteId.Value)
            : null;
        var pickup = data.Pickups.SingleOrDefault(booking => booking.Id == command.BookingId);
        if (target is null
            || command.SourceRouteId.HasValue && source is null
            || pickup is null
            || pickup.PickupDate != data.PlanningRun.PickupDate
            || pickup.Status != BookingStatus.Scheduled
            || source is not null && !source.Stops.Any(stop => stop.BookingId == pickup.Id)
            || source is null && !data.PlanningRun.Unassigned.Any(item => item.BookingId == pickup.Id))
        {
            return new(MoveSuggestedStopStatus.InvalidMove);
        }

        var targetBookingIds = target.Stops.Select(stop => stop.BookingId).ToList();
        if (!targetBookingIds.Contains(pickup.Id))
        {
            targetBookingIds.Add(pickup.Id);
        }

        var sourceBookingIds = source?.Stops
            .Where(stop => stop.BookingId != pickup.Id)
            .Select(stop => stop.BookingId)
            .ToArray() ?? [];
        var pickupsById = data.Pickups.ToDictionary(booking => booking.Id);
        var targetBookings = targetBookingIds.Select(id => pickupsById[id]).ToArray();
        var targetDriver = data.Drivers.SingleOrDefault(driver => driver.DriverId == target.DriverId);
        var sourceDriver = source is null
            ? null
            : data.Drivers.SingleOrDefault(driver => driver.DriverId == source.DriverId);
        if (targetDriver is null || source is not null && sourceDriver is null)
        {
            return new(MoveSuggestedStopStatus.InvalidMove);
        }

        var createdAt = timeProvider.GetUtcNow();
        if (createdAt <= data.PlanningRun.CreatedAt)
        {
            createdAt = data.PlanningRun.CreatedAt.AddTicks(1);
        }

        var planningRun = new RoutePlanningRun(data.PlanningRun.PickupDate, createdAt);
        if (!await store.TryStartPlanningRunAsync(
                planningRun,
                planningRules.DailyRequestLimit,
                cancellationToken))
        {
            throw new RoutePlanningUnavailableException(
                "Route review is unavailable because the planning service daily quota has been reached.");
        }

        try
        {
            var routesToPlan = new List<(Route Route, RoutePlanningDriver Driver, Booking[] Bookings)>
            {
                (target, targetDriver, targetBookings)
            };
            Booking[] sourceBookings = [];
            if (source is not null && sourceBookingIds.Length > 0)
            {
                sourceBookings = sourceBookingIds.Select(id => pickupsById[id]).ToArray();
                routesToPlan.Add((source, sourceDriver!, sourceBookings));
            }

            var plans = await PlanRoutesAsync(routesToPlan, cancellationToken);
            if (source is not null)
            {
                source.TransferStopTo(target, pickup.Id);
            }
            else
            {
                target.AddStops([pickup.Id]);
            }

            var targetPlan = plans[target.Id];
            target.UpdateDraftPlan(
                targetPlan.PlannedDepartureAt,
                targetPlan.TravelTimeSeconds,
                targetPlan.WaitingTimeSeconds,
                targetPlan.Stops);
            if (source is not null && sourceBookings.Length > 0)
            {
                var sourcePlan = plans[source.Id];
                source.UpdateDraftPlan(
                    sourcePlan.PlannedDepartureAt,
                    sourcePlan.TravelTimeSeconds,
                    sourcePlan.WaitingTimeSeconds,
                    sourcePlan.Stops);
            }

            var unassigned = data.PlanningRun.Unassigned
                .Where(item => item.BookingId != pickup.Id)
                .Select(item => new RoutePlanningUnassigned(item.BookingId, item.Reason))
                .ToArray();
            await store.SaveEditedSuggestionAsync(
                data.PlanningRun.Id,
                planningRun,
                source is not null && sourceBookings.Length > 0 ? [source, target] : [target],
                source is not null && sourceBookings.Length == 0 ? [source.Id] : [],
                unassigned,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            planningRun.Fail();
            await store.FailPlanningRunAsync(planningRun, CancellationToken.None);
            throw;
        }
        catch (RoutePlanningUnavailableException)
        {
            planningRun.Fail();
            await store.FailPlanningRunAsync(planningRun, cancellationToken);
            throw;
        }
        catch (InvalidRoutePlanException)
        {
            planningRun.Fail();
            await store.FailPlanningRunAsync(planningRun, cancellationToken);
            throw;
        }
        catch (RoutePlanningConflictException)
        {
            planningRun.Fail();
            await store.FailPlanningRunAsync(planningRun, cancellationToken);
            throw;
        }

        var suggestion = await store.GetSuggestionAsync(planningRun.Id, cancellationToken)
            ?? throw new InvalidOperationException("The updated route suggestion could not be loaded.");
        return new(
            MoveSuggestedStopStatus.Moved,
            suggestion with { LongWaitMinutes = planningRules.LongWaitMinutes });
    }

    private async Task<IReadOnlyDictionary<Guid, ReplannedRoute>> PlanRoutesAsync(
        IReadOnlyList<(Route Route, RoutePlanningDriver Driver, Booking[] Bookings)> routes,
        CancellationToken cancellationToken)
    {
        var slots = bookingRules.Slots.ToDictionary(slot => slot.Name, StringComparer.OrdinalIgnoreCase);
        var pickupIds = new Dictionary<int, Booking>();
        var pickups = routes.SelectMany(item => item.Bookings)
            .Select((booking, index) =>
        {
            if (!slots.TryGetValue(booking.Slot, out var slot)
                || !TimeOnly.TryParse(slot.Start, out var start)
                || !TimeOnly.TryParse(slot.End, out var end))
            {
                throw new InvalidRoutePlanException("A pickup has an invalid time slot.");
            }

            var id = index + 1;
            pickupIds.Add(id, booking);
            return (Pickup: new RoutePlanPickup(
                    id,
                    booking.Id,
                    booking.Latitude,
                    booking.Longitude,
                    checked(decimal.ToInt32(decimal.Ceiling(
                        booking.Items.Sum(item => item.WeightKg) * 1000m))),
                    checked((int)booking.Items.Sum(item =>
                        (decimal)item.LengthCm * item.WidthCm * item.HeightCm)),
                    ToSeconds(start),
                    ToSeconds(end)),
                Booking: booking);
        }).ToArray();
        var vehicles = routes.Select((item, index) =>
        {
            var assignedPickups = pickups
                .Where(pickup => item.Bookings.Any(booking => booking.Id == pickup.Booking.Id))
                .Select(pickup => pickup.Pickup)
                .ToArray();
            var requiredWeight = assignedPickups.Sum(pickup => (long)pickup.WeightGrams);
            var requiredVolume = assignedPickups.Sum(pickup => (long)pickup.VolumeCubicCentimetres);
            // Over-capacity drafts still need time estimates; approval enforces the real limits.
            return new RoutePlanVehicle(
                index + 1,
                item.Driver.DriverId,
                item.Driver.VehicleId,
                checked((int)Math.Min(int.MaxValue, Math.Max(
                    item.Driver.MaxLoadKg * 1000m,
                    requiredWeight))),
                checked((int)Math.Min(int.MaxValue, Math.Max(
                    item.Driver.CargoVolumeM3 * 1_000_000m,
                    requiredVolume))),
                ToSeconds(item.Driver.ShiftStart),
                ToSeconds(item.Driver.ShiftEnd));
        }).ToArray();
        var result = await planner.PlanAsync(
            new RoutePlanInput(routes[0].Route.PickupDate, pickups.Select(item => item.Pickup).ToArray(), vehicles),
            cancellationToken);
        if (result.UnassignedPickupIds.Count != 0
            || result.Routes.Count != routes.Count
            || result.Routes.Select(route => route.VehicleId).Distinct().Count() != routes.Count
            || result.Routes.Any(route => route.VehicleId < 1 || route.VehicleId > routes.Count))
        {
            throw new InvalidRoutePlanException(
                "The route service could not fit these stops within the vehicles' shifts and pickup time slots.");
        }

        var replanned = new Dictionary<Guid, ReplannedRoute>();
        foreach (var routePlan in routes.Select((item, index) => (item.Route, VehicleId: index + 1)))
        {
            var route = result.Routes.SingleOrDefault(item => item.VehicleId == routePlan.VehicleId)
                ?? throw new InvalidRoutePlanException("The route service returned an invalid route.");
            var vehicle = vehicles[routePlan.VehicleId - 1];
            var expectedPickupIds = routes[routePlan.VehicleId - 1].Bookings
                .Select(booking => booking.Id)
                .ToHashSet();
            if (route.Stops.Count != expectedPickupIds.Count
                || route.Stops.Any(stop =>
                    !pickupIds.TryGetValue(stop.PickupId, out var booking)
                    || !expectedPickupIds.Contains(booking.Id))
                || !route.Stops
                    .Select(stop => pickupIds[stop.PickupId].Id)
                    .ToHashSet()
                    .SetEquals(expectedPickupIds)
                || route.DepartureSeconds < vehicle.ShiftStartSeconds
                || route.DepartureSeconds > vehicle.ShiftEndSeconds
                || route.TravelTimeSeconds < 0
                || route.WaitingTimeSeconds < 0)
            {
                throw new InvalidRoutePlanException("The route service returned an invalid route.");
            }

            var plannedStops = new List<PlannedRouteStop>(route.Stops.Count);
            var previousServiceStart = route.DepartureSeconds;
            foreach (var stop in route.Stops)
            {
                if (!pickupIds.TryGetValue(stop.PickupId, out var booking)
                    || !expectedPickupIds.Contains(booking.Id)
                    || stop.ArrivalSeconds < route.DepartureSeconds
                    || stop.WaitingSeconds < 0
                    || stop.ArrivalSeconds > 86_400 - stop.WaitingSeconds)
                {
                    throw new InvalidRoutePlanException("The route service returned an invalid stop.");
                }

                var serviceStart = stop.ArrivalSeconds + stop.WaitingSeconds;
                var pickupPlan = pickups.Single(pickup => pickup.Pickup.Id == stop.PickupId).Pickup;
                if (serviceStart < pickupPlan.WindowStartSeconds
                    || serviceStart > pickupPlan.WindowEndSeconds
                    || serviceStart < vehicle.ShiftStartSeconds
                    || serviceStart > vehicle.ShiftEndSeconds
                    || serviceStart < previousServiceStart
                    || stop.ArrivalSeconds < previousServiceStart)
                {
                    throw new InvalidRoutePlanException(
                        "The route service returned a stop outside its time window.");
                }

                previousServiceStart = serviceStart;
                plannedStops.Add(new PlannedRouteStop(
                    pickupPlan.BookingId,
                    ToUtc(routePlan.Route.PickupDate, serviceStart),
                    stop.WaitingSeconds));
            }

            replanned.Add(routePlan.Route.Id, new ReplannedRoute(
                ToUtc(routePlan.Route.PickupDate, route.DepartureSeconds),
                route.TravelTimeSeconds,
                route.WaitingTimeSeconds,
                plannedStops));
        }

        return replanned;
    }

    private static int ToSeconds(TimeOnly time) =>
        time.Hour * 3600 + time.Minute * 60 + time.Second;

    private static DateTimeOffset ToUtc(DateOnly date, int secondsSinceMidnight)
    {
        var local = date.ToDateTime(
            TimeOnly.FromTimeSpan(TimeSpan.FromSeconds(secondsSinceMidnight)),
            DateTimeKind.Unspecified);
        return new DateTimeOffset(
            TimeZoneInfo.ConvertTimeToUtc(local, AucklandTimeZone),
            TimeSpan.Zero);
    }

    private sealed record ReplannedRoute(
        DateTimeOffset PlannedDepartureAt,
        int TravelTimeSeconds,
        int WaitingTimeSeconds,
        IReadOnlyList<PlannedRouteStop> Stops);
}
