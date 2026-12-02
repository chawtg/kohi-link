using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

public sealed record CustomerBookingSummary(
    string Reference,
    DateOnly PickupDate,
    string Slot,
    BookingStatus Status,
    bool CanCancel = false,
    string? CancellationUnavailableMessage = null,
    bool CanReschedule = false,
    string? ReschedulingUnavailableMessage = null);

public interface ICustomerBookingReader
{
    Task<IReadOnlyList<CustomerBookingSummary>> ListForCustomerAsync(
        string customerId,
        CancellationToken cancellationToken);
}

public sealed class ListCustomerBookingsHandler(
    ICustomerBookingReader bookingReader,
    BookingRules rules,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<CustomerBookingSummary>> HandleAsync(
        string customerId,
        CancellationToken cancellationToken)
    {
        var bookings = await bookingReader.ListForCustomerAsync(customerId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        return bookings
            .Select(booking =>
            {
                var eligibility = CustomerBookingCancellationPolicy.Evaluate(
                    booking.Status,
                    booking.PickupDate,
                    now,
                    rules.BookingLeadHours);
                var reschedulingEligibility = CustomerBookingReschedulingPolicy.Evaluate(
                    booking.Status,
                    booking.PickupDate,
                    now,
                    rules.BookingLeadHours);
                return booking with
                {
                    CanCancel = eligibility.CanCancel,
                    CancellationUnavailableMessage = eligibility.Message,
                    CanReschedule = reschedulingEligibility.CanReschedule,
                    ReschedulingUnavailableMessage = reschedulingEligibility.Message
                };
            })
            .ToArray();
    }
}
