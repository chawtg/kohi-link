using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

/// <summary>
/// Sends status notifications after persistence. Provider failures must be logged and must not
/// propagate to the status-changing use case.
/// </summary>
public interface IBookingStatusNotificationService
{
    Task NotifyAsync(Booking booking, CancellationToken cancellationToken);
}

public static class BookingStatusNotificationPolicy
{
    public static bool ShouldNotify(BookingStatus status) =>
        status is BookingStatus.Scheduled
            or BookingStatus.Assigned
            or BookingStatus.Collected
            or BookingStatus.Failed
            or BookingStatus.Cancelled;
}
