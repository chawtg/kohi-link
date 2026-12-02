using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;

namespace KohiLink.Application.Routing;

public sealed class RoutePlanningRules
{
    public int MaxDriversPerRun { get; set; } = 3;
    public int LongWaitMinutes { get; set; } = 60;
    public int DailyRequestLimit { get; set; } = 500;
}

public sealed record RoutePlanningDriver(
    string DriverId,
    string DriverName,
    Guid VehicleId,
    string VehicleRegistration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3,
    TimeOnly ShiftStart,
    TimeOnly ShiftEnd);

public sealed record RouteSuggestionData(
    IReadOnlyList<Booking> Pickups,
    IReadOnlyList<RoutePlanningDriver> Drivers);

public sealed record RouteSuggestionEditData(
    RoutePlanningRun PlanningRun,
    IReadOnlyList<Route> Routes,
    IReadOnlyList<RoutePlanningDriver> Drivers,
    IReadOnlyList<Booking> Pickups);

public sealed record RoutePlanPickup(
    int Id,
    Guid BookingId,
    double Latitude,
    double Longitude,
    int WeightGrams,
    int VolumeCubicCentimetres,
    int WindowStartSeconds,
    int WindowEndSeconds);

public sealed record RoutePlanVehicle(
    int Id,
    string DriverId,
    Guid VehicleId,
    int CapacityWeightGrams,
    int CapacityVolumeCubicCentimetres,
    int ShiftStartSeconds,
    int ShiftEndSeconds);

public sealed record RoutePlanInput(
    DateOnly PickupDate,
    IReadOnlyList<RoutePlanPickup> Pickups,
    IReadOnlyList<RoutePlanVehicle> Vehicles);

public sealed record RoutePlanStop(int PickupId, int ArrivalSeconds, int WaitingSeconds);

public sealed record RoutePlanRoute(
    int VehicleId,
    int DepartureSeconds,
    int TravelTimeSeconds,
    int WaitingTimeSeconds,
    IReadOnlyList<RoutePlanStop> Stops);

public sealed record RoutePlanResult(
    IReadOnlyList<RoutePlanRoute> Routes,
    IReadOnlyList<int> UnassignedPickupIds);

public interface IRoutePlanner
{
    Task<RoutePlanResult> PlanAsync(RoutePlanInput input, CancellationToken cancellationToken);
}

public interface IRouteSuggestionStore
{
    Task<RouteSuggestionData> GetSuggestionDataAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken);

    Task<bool> TryStartPlanningRunAsync(
        RoutePlanningRun planningRun,
        int dailyRequestLimit,
        CancellationToken cancellationToken);

    Task SaveSuggestionAsync(
        DateOnly pickupDate,
        IReadOnlyList<Route> routes,
        RoutePlanningRun planningRun,
        IReadOnlyList<RoutePlanningUnassigned> unassigned,
        CancellationToken cancellationToken);

    Task<RouteSuggestionEditData?> GetSuggestionForEditAsync(
        Guid planningRunId,
        CancellationToken cancellationToken);

    Task SaveEditedSuggestionAsync(
        Guid previousPlanningRunId,
        RoutePlanningRun planningRun,
        IReadOnlyList<Route> changedRoutes,
        IReadOnlyList<Guid> removedRouteIds,
        IReadOnlyList<RoutePlanningUnassigned> unassigned,
        CancellationToken cancellationToken);

    Task FailPlanningRunAsync(
        RoutePlanningRun planningRun,
        CancellationToken cancellationToken);

    Task<CoordinatorRouteSuggestion?> GetSuggestionAsync(
        Guid planningRunId,
        CancellationToken cancellationToken);

    Task<CoordinatorRouteSuggestion?> GetLatestSuggestionAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken);
}

/// <summary>A scheduled pickup that could not be placed on a suggested route.</summary>
public sealed record UnassignedPickup(Guid BookingId, string Reference, string Reason);

/// <summary>The saved draft routes and unassigned pickups from one planning run.</summary>
public sealed record CoordinatorRouteSuggestion(
    Guid PlanningRunId,
    DateOnly PickupDate,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ManualRouteView> Routes,
    IReadOnlyList<UnassignedPickup> Unassigned,
    int LongWaitMinutes = 60);

public sealed record SuggestRoutesCommand(
    DateOnly PickupDate,
    IReadOnlyList<string>? DriverIds);

public enum SuggestRoutesStatus
{
    Suggested,
    InvalidPickupDate,
    NoAvailableDrivers,
    DriverSelectionRequired,
    InvalidDriverSelection,
    NoScheduledPickups
}

public sealed record SuggestRoutesResult(
    SuggestRoutesStatus Status,
    CoordinatorRouteSuggestion? Suggestion = null);

public sealed class RoutePlanningUnavailableException : Exception
{
    public RoutePlanningUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class InvalidRoutePlanException : Exception
{
    public InvalidRoutePlanException(string message) : base(message)
    {
    }
}

public sealed class RoutePlanningConflictException : Exception
{
    public RoutePlanningConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class SuggestRoutesHandler(
    IRouteSuggestionStore store,
    IRoutePlanner planner,
    BookingRules bookingRules,
    RoutePlanningRules planningRules,
    TimeProvider timeProvider)
{
    private static readonly TimeZoneInfo AucklandTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

    public async Task<SuggestRoutesResult> HandleAsync(
        SuggestRoutesCommand command,
        CancellationToken cancellationToken)
    {
        if (command.PickupDate == default)
        {
            return new(SuggestRoutesStatus.InvalidPickupDate);
        }

        var data = await store.GetSuggestionDataAsync(command.PickupDate, cancellationToken);
        if (data.Drivers.Count == 0)
        {
            return new(SuggestRoutesStatus.NoAvailableDrivers);
        }

        var drivers = SelectDrivers(data.Drivers, command.DriverIds, out var selectionStatus);
        if (selectionStatus.HasValue)
        {
            return new(selectionStatus.Value);
        }

        if (data.Pickups.Count == 0)
        {
            return new(SuggestRoutesStatus.NoScheduledPickups);
        }

        var input = CreateInput(command.PickupDate, data.Pickups, drivers);
        var run = new RoutePlanningRun(command.PickupDate, timeProvider.GetUtcNow());
        if (!await store.TryStartPlanningRunAsync(
                run,
                planningRules.DailyRequestLimit,
                cancellationToken))
        {
            throw new RoutePlanningUnavailableException(
                "Route suggestion is unavailable because the planning service daily quota has been reached. "
                + "You can still assign pickups manually.");
        }

        try
        {
            var result = await planner.PlanAsync(input, cancellationToken);
            var routes = MapAndValidateResult(command.PickupDate, drivers, input, result);
            var pickupByPlannerId = input.Pickups.ToDictionary(
                pickup => pickup.Id,
                pickup => data.Pickups.Single(booking => booking.Id == pickup.BookingId));
            var unassigned = result.UnassignedPickupIds
                .Select(id => pickupByPlannerId[id])
                .Select(booking => new RoutePlanningUnassigned(
                    booking.Id,
                    GetUnassignedReason(booking, drivers)))
                .ToArray();
            await store.SaveSuggestionAsync(
                command.PickupDate,
                routes,
                run,
                unassigned,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            run.Fail();
            await store.FailPlanningRunAsync(run, CancellationToken.None);
            throw;
        }
        catch (RoutePlanningUnavailableException)
        {
            run.Fail();
            await store.FailPlanningRunAsync(run, cancellationToken);
            throw;
        }
        catch (InvalidRoutePlanException)
        {
            run.Fail();
            await store.FailPlanningRunAsync(run, cancellationToken);
            throw;
        }
        catch (RoutePlanningConflictException)
        {
            run.Fail();
            await store.FailPlanningRunAsync(run, cancellationToken);
            throw;
        }

        var suggestion = await store.GetSuggestionAsync(run.Id, cancellationToken)
            ?? throw new InvalidOperationException("The saved route suggestion could not be loaded.");
        return new(
            SuggestRoutesStatus.Suggested,
            suggestion with { LongWaitMinutes = planningRules.LongWaitMinutes });
    }

    private IReadOnlyList<RoutePlanningDriver> SelectDrivers(
        IReadOnlyList<RoutePlanningDriver> availableDrivers,
        IReadOnlyList<string>? selectedDriverIds,
        out SuggestRoutesStatus? error)
    {
        error = null;
        var maximumDrivers = Math.Min(planningRules.MaxDriversPerRun, 3);
        if (availableDrivers.Count <= maximumDrivers)
        {
            if (selectedDriverIds is { Count: > 0 }
                && (selectedDriverIds.Distinct(StringComparer.Ordinal).Count() != selectedDriverIds.Count
                    || selectedDriverIds.Any(id =>
                        availableDrivers.All(driver => driver.DriverId != id))))
            {
                error = SuggestRoutesStatus.InvalidDriverSelection;
                return [];
            }

            return availableDrivers;
        }

        if (selectedDriverIds is null || selectedDriverIds.Count == 0)
        {
            error = SuggestRoutesStatus.DriverSelectionRequired;
            return [];
        }

        if (selectedDriverIds.Count > maximumDrivers
            || selectedDriverIds.Distinct(StringComparer.Ordinal).Count() != selectedDriverIds.Count
            || selectedDriverIds.Any(id => availableDrivers.All(driver => driver.DriverId != id)))
        {
            error = SuggestRoutesStatus.InvalidDriverSelection;
            return [];
        }

        return selectedDriverIds
            .Select(id => availableDrivers.Single(driver => driver.DriverId == id))
            .ToArray();
    }

    private RoutePlanInput CreateInput(
        DateOnly pickupDate,
        IReadOnlyList<Booking> bookings,
        IReadOnlyList<RoutePlanningDriver> drivers)
    {
        var slots = bookingRules.Slots.ToDictionary(
            slot => slot.Name,
            StringComparer.OrdinalIgnoreCase);
        var pickups = bookings.Select((booking, index) =>
        {
            if (!slots.TryGetValue(booking.Slot, out var slot)
                || !TimeOnly.TryParse(slot.Start, out var start)
                || !TimeOnly.TryParse(slot.End, out var end))
            {
                throw new InvalidOperationException($"Booking {booking.Id} has an invalid time slot.");
            }

            return new RoutePlanPickup(
                index + 1,
                booking.Id,
                booking.Latitude,
                booking.Longitude,
                checked(decimal.ToInt32(decimal.Ceiling(
                    booking.Items.Sum(item => item.WeightKg) * 1000m))),
                checked((int)booking.Items.Sum(item =>
                    (decimal)item.LengthCm * item.WidthCm * item.HeightCm)),
                start.Hour * 3600 + start.Minute * 60 + start.Second,
                end.Hour * 3600 + end.Minute * 60 + end.Second);
        }).ToArray();
        var vehicles = drivers.Select((driver, index) => new RoutePlanVehicle(
            index + 1,
            driver.DriverId,
            driver.VehicleId,
            checked(decimal.ToInt32(driver.MaxLoadKg * 1000m)),
            checked(decimal.ToInt32(driver.CargoVolumeM3 * 1_000_000m)),
            ToSeconds(driver.ShiftStart),
            ToSeconds(driver.ShiftEnd))).ToArray();

        return new(pickupDate, pickups, vehicles);
    }

    private IReadOnlyList<Route> MapAndValidateResult(
        DateOnly pickupDate,
        IReadOnlyList<RoutePlanningDriver> drivers,
        RoutePlanInput input,
        RoutePlanResult result)
    {
        var pickupsById = input.Pickups.ToDictionary(pickup => pickup.Id);
        var vehiclesById = input.Vehicles.ToDictionary(vehicle => vehicle.Id);
        var driverById = drivers.ToDictionary(driver => driver.DriverId, StringComparer.Ordinal);
        var occurrences = new Dictionary<int, int>();
        var usedVehicles = new HashSet<int>();
        var mappedRoutes = new List<Route>(result.Routes.Count);
        var now = timeProvider.GetUtcNow();

        foreach (var route in result.Routes)
        {
            if (!vehiclesById.TryGetValue(route.VehicleId, out var vehicle)
                || !usedVehicles.Add(route.VehicleId)
                || route.Stops.Count == 0
                || route.DepartureSeconds < 0
                || route.DepartureSeconds > 86_400
                || route.DepartureSeconds < vehicle.ShiftStartSeconds
                || route.DepartureSeconds > vehicle.ShiftEndSeconds
                || route.TravelTimeSeconds < 0
                || route.WaitingTimeSeconds < 0)
            {
                throw new InvalidRoutePlanException("The route service returned an invalid route.");
            }

            var totalsWeight = 0;
            var totalsVolume = 0;
            var plannedStops = new List<PlannedRouteStop>(route.Stops.Count);
            var previousServiceStart = route.DepartureSeconds;
            foreach (var stop in route.Stops)
            {
                if (!pickupsById.TryGetValue(stop.PickupId, out var pickup)
                    || stop.ArrivalSeconds < 0
                    || stop.WaitingSeconds < 0
                    || stop.WaitingSeconds > 86_400
                    || stop.ArrivalSeconds > 86_400 - stop.WaitingSeconds)
                {
                    throw new InvalidRoutePlanException("The route service returned an invalid stop.");
                }

                occurrences[stop.PickupId] = occurrences.GetValueOrDefault(stop.PickupId) + 1;
                totalsWeight = checked(totalsWeight + pickup.WeightGrams);
                totalsVolume = checked(totalsVolume + pickup.VolumeCubicCentimetres);
                var serviceStart = stop.ArrivalSeconds + stop.WaitingSeconds;
                if (serviceStart < pickup.WindowStartSeconds
                    || serviceStart > pickup.WindowEndSeconds
                    || serviceStart < vehicle.ShiftStartSeconds
                    || serviceStart > vehicle.ShiftEndSeconds
                    || serviceStart < previousServiceStart
                    || stop.ArrivalSeconds < previousServiceStart
                    || stop.ArrivalSeconds < route.DepartureSeconds)
                {
                    throw new InvalidRoutePlanException("The route service returned a stop outside its time window.");
                }

                previousServiceStart = serviceStart;
                plannedStops.Add(new PlannedRouteStop(
                    pickup.BookingId,
                    ToUtc(pickupDate, serviceStart),
                    stop.WaitingSeconds));
            }

            if (totalsWeight > vehicle.CapacityWeightGrams
                || totalsVolume > vehicle.CapacityVolumeCubicCentimetres)
            {
                throw new InvalidRoutePlanException("The route service returned a route over vehicle capacity.");
            }

            var driver = driverById[vehicle.DriverId];
            mappedRoutes.Add(Route.CreateDraft(
                driver.DriverId,
                pickupDate,
                driver.VehicleId,
                now,
                ToUtc(pickupDate, route.DepartureSeconds),
                route.TravelTimeSeconds,
                route.WaitingTimeSeconds,
                plannedStops));
        }

        var unassigned = result.UnassignedPickupIds;
        if (unassigned.Distinct().Count() != unassigned.Count
            || unassigned.Any(id => !pickupsById.ContainsKey(id))
            || unassigned.Any(occurrences.ContainsKey)
            || occurrences.Values.Any(count => count != 1)
            || pickupsById.Keys.Any(id =>
                !occurrences.ContainsKey(id) && !unassigned.Contains(id)))
        {
            throw new InvalidRoutePlanException("The route service returned an incomplete or duplicate pickup assignment.");
        }

        return mappedRoutes;
    }

    private string GetUnassignedReason(
        Booking booking,
        IReadOnlyList<RoutePlanningDriver> drivers)
    {
        var weightKg = booking.Items.Sum(item => item.WeightKg);
        var volumeM3 = PickupMetrics.GetVolumeM3(booking);
        if (drivers.All(driver =>
                weightKg > driver.MaxLoadKg || volumeM3 > driver.CargoVolumeM3))
        {
            return "Over capacity";
        }

        var slot = booking.Slot;
        var slotRule = bookingRules.Slots.SingleOrDefault(item =>
            string.Equals(item.Name, slot, StringComparison.OrdinalIgnoreCase));
        if (slotRule is not null
            && TimeOnly.TryParse(slotRule.Start, out var slotStart)
            && TimeOnly.TryParse(slotRule.End, out var slotEnd)
            && drivers.All(driver => slotEnd <= driver.ShiftStart || slotStart >= driver.ShiftEnd))
        {
            return "Outside shift";
        }

        return "Could not fit with the other pickups";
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
}

public sealed class GetLatestRouteSuggestionHandler(
    IRouteSuggestionStore store,
    RoutePlanningRules rules)
{
    public async Task<CoordinatorRouteSuggestion?> HandleAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        var suggestion = await store.GetLatestSuggestionAsync(pickupDate, cancellationToken);
        return suggestion is null ? null : suggestion with { LongWaitMinutes = rules.LongWaitMinutes };
    }
}
