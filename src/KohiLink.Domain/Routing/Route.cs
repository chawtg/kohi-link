namespace KohiLink.Domain.Routing;

public sealed class Route
{
    private readonly List<RouteStop> _stops;

    public Guid Id { get; private set; }
    public string DriverId { get; private set; }
    public DateOnly PickupDate { get; private set; }
    public Guid VehicleId { get; private set; }
    public RouteStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? PlannedDepartureAt { get; private set; }
    public int? TotalTravelTimeSeconds { get; private set; }
    public int? TotalWaitingTimeSeconds { get; private set; }
    public IReadOnlyCollection<RouteStop> Stops => _stops;

    private Route()
    {
        DriverId = string.Empty;
        _stops = [];
    }

    public Route(string driverId, DateOnly pickupDate, Guid vehicleId, DateTimeOffset createdAt)
        : this()
    {
        Id = Guid.NewGuid();
        DriverId = driverId;
        PickupDate = pickupDate;
        VehicleId = vehicleId;
        Status = RouteStatus.Approved;
        CreatedAt = createdAt;
    }

    public static Route CreateDraft(
        string driverId,
        DateOnly pickupDate,
        Guid vehicleId,
        DateTimeOffset createdAt,
        DateTimeOffset plannedDepartureAt,
        int totalTravelTimeSeconds,
        int totalWaitingTimeSeconds,
        IEnumerable<PlannedRouteStop> stops)
    {
        if (totalTravelTimeSeconds < 0 || totalWaitingTimeSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalTravelTimeSeconds));
        }

        var route = new Route(driverId, pickupDate, vehicleId, createdAt)
        {
            Status = RouteStatus.Draft,
            PlannedDepartureAt = plannedDepartureAt,
            TotalTravelTimeSeconds = totalTravelTimeSeconds,
            TotalWaitingTimeSeconds = totalWaitingTimeSeconds
        };
        var plannedStops = stops.ToArray();
        route.AddStops(plannedStops.Select(stop => stop.BookingId));
        foreach (var stop in plannedStops)
        {
            route._stops.Single(item => item.BookingId == stop.BookingId)
                .SetPlan(stop.PlannedArrivalAt, stop.WaitingTimeSeconds);
        }

        return route;
    }

    public void AddStops(IEnumerable<Guid> bookingIds)
    {
        var ids = bookingIds.ToArray();
        if (ids.Length == 0 || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
        {
            throw new ArgumentException("Route stops must contain distinct booking IDs.", nameof(bookingIds));
        }

        var existingIds = _stops.Select(stop => stop.BookingId).ToHashSet();
        if (ids.Any(existingIds.Contains))
        {
            throw new InvalidOperationException("A booking cannot appear more than once on a route.");
        }

        var nextSequence = _stops.Count + 1;
        _stops.AddRange(ids.Select((bookingId, index) =>
            new RouteStop(Id, bookingId, nextSequence + index)));
    }

    public bool RemoveStop(Guid bookingId)
    {
        var stop = _stops.SingleOrDefault(item => item.BookingId == bookingId && item.IsActive);
        if (stop is null)
        {
            return false;
        }

        _stops.Remove(stop);
        // EF temporarily negates sequence numbers to avoid unique-index collisions while reordering.
        var remainingStops = _stops.OrderBy(item => Math.Abs(item.SequenceNumber)).ToArray();
        for (var index = 0; index < remainingStops.Length; index++)
        {
            remainingStops[index].SetSequenceNumber(index + 1);
        }

        return true;
    }

    public bool SetStopOrder(IReadOnlyList<Guid> orderedBookingIds)
    {
        if (orderedBookingIds.Count != _stops.Count
            || orderedBookingIds.Distinct().Count() != _stops.Count
            || !orderedBookingIds.ToHashSet().SetEquals(_stops.Select(stop => stop.BookingId)))
        {
            return false;
        }

        var stopsByBookingId = _stops.ToDictionary(stop => stop.BookingId);
        for (var index = 0; index < orderedBookingIds.Count; index++)
        {
            stopsByBookingId[orderedBookingIds[index]].SetSequenceNumber(index + 1);
        }

        return true;
    }

    public void TransferStopTo(Route destination, Guid bookingId)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (Status != RouteStatus.Draft
            || destination.Status != RouteStatus.Draft
            || Id == destination.Id
            || PickupDate != destination.PickupDate)
        {
            throw new InvalidOperationException("Stops can only be moved between draft routes for the same date.");
        }

        var stop = _stops.SingleOrDefault(item => item.BookingId == bookingId)
            ?? throw new InvalidOperationException("The pickup is not on the source route.");
        if (destination._stops.Any(item => item.BookingId == bookingId))
        {
            throw new InvalidOperationException("A pickup cannot appear more than once on a route.");
        }

        _stops.Remove(stop);
        stop.MoveTo(destination.Id, destination._stops.Count + 1);
        destination._stops.Add(stop);
    }

    public void UpdateDraftPlan(
        DateTimeOffset plannedDepartureAt,
        int totalTravelTimeSeconds,
        int totalWaitingTimeSeconds,
        IEnumerable<PlannedRouteStop> stops)
    {
        if (Status != RouteStatus.Draft)
        {
            throw new InvalidOperationException("Only a draft route can be replanned.");
        }

        if (totalTravelTimeSeconds < 0 || totalWaitingTimeSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalTravelTimeSeconds));
        }

        var plannedStops = stops.ToArray();
        if (plannedStops.Length == 0
            || plannedStops.Select(stop => stop.BookingId).Distinct().Count() != plannedStops.Length
            || !plannedStops.Select(stop => stop.BookingId).ToHashSet()
                .SetEquals(_stops.Select(stop => stop.BookingId)))
        {
            throw new ArgumentException("The plan must include every route stop exactly once.", nameof(stops));
        }

        var stopsByBookingId = _stops.ToDictionary(stop => stop.BookingId);
        for (var index = 0; index < plannedStops.Length; index++)
        {
            var plannedStop = plannedStops[index];
            var routeStop = stopsByBookingId[plannedStop.BookingId];
            routeStop.SetSequenceNumber(index + 1);
            routeStop.SetPlan(plannedStop.PlannedArrivalAt, plannedStop.WaitingTimeSeconds);
        }

        PlannedDepartureAt = plannedDepartureAt;
        TotalTravelTimeSeconds = totalTravelTimeSeconds;
        TotalWaitingTimeSeconds = totalWaitingTimeSeconds;
    }

    public void Approve()
    {
        if (Status != RouteStatus.Draft || _stops.Count == 0)
        {
            throw new InvalidOperationException("Only a non-empty draft route can be approved.");
        }

        Status = RouteStatus.Approved;
    }
}

public sealed record PlannedRouteStop(
    Guid BookingId,
    DateTimeOffset PlannedArrivalAt,
    int WaitingTimeSeconds);
