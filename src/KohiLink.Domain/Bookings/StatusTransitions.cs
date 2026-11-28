namespace KohiLink.Domain.Bookings;

public static class StatusTransitions
{
    private static readonly IReadOnlyDictionary<BookingStatus, BookingStatus[]> Allowed =
        new Dictionary<BookingStatus, BookingStatus[]>
        {
            [BookingStatus.Requested] = [BookingStatus.Scheduled, BookingStatus.Cancelled, BookingStatus.Rescheduled],
            [BookingStatus.Scheduled] = [BookingStatus.Assigned, BookingStatus.Cancelled, BookingStatus.Rescheduled],
            [BookingStatus.Assigned] = [BookingStatus.Scheduled, BookingStatus.EnRoute, BookingStatus.Cancelled, BookingStatus.Rescheduled],
            [BookingStatus.EnRoute] = [BookingStatus.Collected, BookingStatus.Failed, BookingStatus.Cancelled],
            [BookingStatus.Failed] = [BookingStatus.Rescheduled, BookingStatus.Cancelled],
            [BookingStatus.Rescheduled] = [BookingStatus.Scheduled, BookingStatus.Cancelled],
            [BookingStatus.Collected] = [],
            [BookingStatus.Cancelled] = []
        };

    public static bool IsAllowed(BookingStatus from, BookingStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static bool IsFinal(BookingStatus status) => Allowed[status].Length == 0;
}
