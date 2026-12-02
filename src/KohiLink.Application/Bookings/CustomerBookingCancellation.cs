using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

public sealed record CustomerBookingCancellationEligibility(
    bool CanCancel,
    string? Message);

public static class CustomerBookingCancellationPolicy
{
    public static CustomerBookingCancellationEligibility Evaluate(
        BookingStatus status,
        DateOnly pickupDate,
        DateTimeOffset now,
        int bookingLeadHours)
    {
        if (status == BookingStatus.Failed)
        {
            return new(false, "Failed bookings cannot be cancelled. You can reschedule this booking or contact the coordinator.");
        }

        if (status is not (
            BookingStatus.Requested
            or BookingStatus.Scheduled
            or BookingStatus.Assigned
            or BookingStatus.Rescheduled))
        {
            return new(
                false,
                status == BookingStatus.Cancelled
                    ? "This booking is already cancelled."
                    : "This booking cannot be cancelled.");
        }

        return BookingTimeRules.IsWithinLeadTime(pickupDate, now, bookingLeadHours)
            ? new(true, null)
            : new(false, "The 48-hour cancellation window has passed. Please contact the coordinator.");
    }
}

public interface ICustomerBookingStore
{
    Task<Booking?> FindForCustomerByReferenceAsync(
        string customerId,
        string reference,
        CancellationToken cancellationToken);

    Task SaveStatusChangeAsync(
        Booking booking,
        BookingStatusHistory history,
        CancellationToken cancellationToken);

    Task SaveRescheduledStatusChangeAsync(
        Booking booking,
        BookingStatusHistory history,
        CancellationToken cancellationToken);
}

public enum CancelCustomerBookingStatus
{
    Cancelled,
    NotFound,
    NotAvailable
}

public sealed record CancelCustomerBookingResult(
    CancelCustomerBookingStatus Status,
    string? Message = null);

public sealed record CancelCustomerBookingCommand(
    string CustomerId,
    string Reference);

public sealed class CancelCustomerBookingHandler(
    ICustomerBookingStore bookingStore,
    IBookingStatusNotificationService notifications,
    BookingRules rules,
    TimeProvider timeProvider)
{
    public async Task<CancelCustomerBookingResult> HandleAsync(
        CancelCustomerBookingCommand command,
        CancellationToken cancellationToken)
    {
        var booking = await bookingStore.FindForCustomerByReferenceAsync(
            command.CustomerId,
            command.Reference,
            cancellationToken);
        if (booking is null)
        {
            return new(CancelCustomerBookingStatus.NotFound);
        }

        if (booking.Status == BookingStatus.Cancelled)
        {
            return new(CancelCustomerBookingStatus.Cancelled);
        }

        var now = timeProvider.GetUtcNow();
        var eligibility = CustomerBookingCancellationPolicy.Evaluate(
            booking.Status,
            booking.PickupDate,
            now,
            rules.BookingLeadHours);
        if (!eligibility.CanCancel)
        {
            return new(CancelCustomerBookingStatus.NotAvailable, eligibility.Message);
        }

        var previousStatus = booking.Status;
        booking.ChangeStatus(BookingStatus.Cancelled);
        var history = new BookingStatusHistory(
            booking.Id,
            previousStatus,
            BookingStatus.Cancelled,
            command.CustomerId,
            now);

        await bookingStore.SaveStatusChangeAsync(booking, history, cancellationToken);
        await notifications.NotifyAsync(booking, cancellationToken);
        return new(CancelCustomerBookingStatus.Cancelled);
    }
}
