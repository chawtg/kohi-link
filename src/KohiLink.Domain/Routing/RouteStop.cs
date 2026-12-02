namespace KohiLink.Domain.Routing;

public sealed class RouteStop
{
    public Guid Id { get; private set; }
    public Guid RouteId { get; private set; }
    public Guid BookingId { get; private set; }
    public int SequenceNumber { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset? ArrivedAt { get; private set; }
    public DateTimeOffset? PlannedArrivalAt { get; private set; }
    public int? WaitingTimeSeconds { get; private set; }

    private RouteStop()
    {
    }

    internal RouteStop(Guid routeId, Guid bookingId, int sequenceNumber)
    {
        Id = Guid.NewGuid();
        RouteId = routeId;
        BookingId = bookingId;
        SequenceNumber = sequenceNumber;
        IsActive = true;
    }

    internal void SetSequenceNumber(int sequenceNumber)
    {
        if (sequenceNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sequenceNumber));
        }

        SequenceNumber = sequenceNumber;
    }

    internal void MoveTo(Guid routeId, int sequenceNumber)
    {
        if (routeId == Guid.Empty || sequenceNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(routeId));
        }

        RouteId = routeId;
        SequenceNumber = sequenceNumber;
    }

    internal void SetPlan(DateTimeOffset plannedArrivalAt, int waitingTimeSeconds)
    {
        if (waitingTimeSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(waitingTimeSeconds));
        }

        PlannedArrivalAt = plannedArrivalAt;
        WaitingTimeSeconds = waitingTimeSeconds;
    }

    public void RecordArrival(DateTimeOffset arrivedAt)
    {
        if (ArrivedAt.HasValue)
        {
            throw new InvalidOperationException("The stop arrival time has already been recorded.");
        }

        ArrivedAt = arrivedAt;
    }
}
