namespace KohiLink.Domain.Bookings;

public enum BookingStatus
{
    Requested,
    Scheduled,
    Assigned,
    EnRoute,
    Collected,
    Failed,
    Cancelled,
    Rescheduled
}
