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
}

public sealed record PlannedRouteStop(
    Guid BookingId,
    DateTimeOffset PlannedArrivalAt,
    int WaitingTimeSeconds);
