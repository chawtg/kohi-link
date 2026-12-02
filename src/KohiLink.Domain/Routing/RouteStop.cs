namespace KohiLink.Domain.Routing;

public sealed class RouteStop
{
    public Guid Id { get; private set; }
    public Guid RouteId { get; private set; }
    public Guid BookingId { get; private set; }
    public int SequenceNumber { get; private set; }
    public bool IsActive { get; private set; }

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
}
