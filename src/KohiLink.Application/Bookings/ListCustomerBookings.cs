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
    string? ReschedulingUnavailableMessage = null,
    DateTimeOffset? PlannedArrivalAt = null);

public sealed record CustomerBookingDetailData(
    Booking Booking,
    DateTimeOffset? PlannedArrivalAt);

public sealed record CustomerBookingDetails(
    string Reference,
    DateOnly PickupDate,
    string Slot,
    string Status,
    IReadOnlyList<CoordinatorBookingItem> Items,
    DateTimeOffset? PlannedArrivalAt,
    bool CanCancel,
    string? CancellationUnavailableMessage,
    bool CanReschedule,
    string? ReschedulingUnavailableMessage);

public interface ICustomerBookingReader
{
    Task<IReadOnlyList<CustomerBookingSummary>> ListForCustomerAsync(
        string customerId,
        CancellationToken cancellationToken);

    Task<CustomerBookingDetailData?> FindDetailsForCustomerAsync(
        string customerId,
        string reference,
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

public sealed class GetCustomerBookingDetailsHandler(
    ICustomerBookingReader bookingReader,
    BookingRules rules,
    TimeProvider timeProvider)
{
    public async Task<CustomerBookingDetails?> HandleAsync(
        string customerId,
        string reference,
        CancellationToken cancellationToken)
    {
        var data = await bookingReader.FindDetailsForCustomerAsync(
            customerId,
            reference,
            cancellationToken);
        if (data is null)
        {
            return null;
        }

        var booking = data.Booking;
        var cancellation = CustomerBookingCancellationPolicy.Evaluate(
            booking.Status,
            booking.PickupDate,
            timeProvider.GetUtcNow(),
            rules.BookingLeadHours);
        var rescheduling = CustomerBookingReschedulingPolicy.Evaluate(
            booking.Status,
            booking.PickupDate,
            timeProvider.GetUtcNow(),
            rules.BookingLeadHours);

        return new CustomerBookingDetails(
            booking.Reference,
            booking.PickupDate,
            booking.Slot,
            BookingStatusNames.Format(booking.Status),
            booking.Items
                .Select(item => new CoordinatorBookingItem(item.SizePreset, item.WeightKg))
                .ToArray(),
            data.PlannedArrivalAt,
            cancellation.CanCancel,
            cancellation.Message,
            rescheduling.CanReschedule,
            rescheduling.Message);
    }
}
