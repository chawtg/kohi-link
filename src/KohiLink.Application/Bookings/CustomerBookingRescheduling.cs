using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

public sealed record CustomerBookingReschedulingEligibility(
    bool CanReschedule,
    string? Message);

public static class CustomerBookingReschedulingPolicy
{
    public static CustomerBookingReschedulingEligibility Evaluate(
        BookingStatus status,
        DateOnly pickupDate,
        DateTimeOffset now,
        int bookingLeadHours)
    {
        if (status == BookingStatus.Failed)
        {
            return new(true, null);
        }

        if (status is not (
            BookingStatus.Requested
            or BookingStatus.Scheduled
            or BookingStatus.Assigned))
        {
            return new(false, "This booking cannot be rescheduled.");
        }

        return BookingTimeRules.IsWithinLeadTime(pickupDate, now, bookingLeadHours)
            ? new(true, null)
            : new(false, "The 48-hour rescheduling window has passed. Please contact the coordinator.");
    }
}

public sealed record RescheduleCustomerBookingCommand(
    string CustomerId,
    string Reference,
    DateOnly PickupDate,
    string? Slot);

public enum RescheduleCustomerBookingStatus
{
    Rescheduled,
    NotFound,
    NotAvailable,
    InvalidRequest
}

public sealed record RescheduleCustomerBookingResult(
    RescheduleCustomerBookingStatus Status,
    string? Message = null)
{
    public IReadOnlyDictionary<string, string[]> Errors { get; init; } =
        new Dictionary<string, string[]>();
}

public sealed class RescheduleCustomerBookingHandler(
    ICustomerBookingStore bookingStore,
    BookingRules rules,
    TimeProvider timeProvider)
{
    public async Task<RescheduleCustomerBookingResult> HandleAsync(
        RescheduleCustomerBookingCommand command,
        CancellationToken cancellationToken)
    {
        var booking = await bookingStore.FindForCustomerByReferenceAsync(
            command.CustomerId,
            command.Reference,
            cancellationToken);
        if (booking is null)
        {
            return new(RescheduleCustomerBookingStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        var eligibility = CustomerBookingReschedulingPolicy.Evaluate(
            booking.Status,
            booking.PickupDate,
            now,
            rules.BookingLeadHours);
        if (!eligibility.CanReschedule)
        {
            return new(RescheduleCustomerBookingStatus.NotAvailable, eligibility.Message);
        }

        if (!BookingTimeRules.IsWithinLeadTime(command.PickupDate, now, rules.BookingLeadHours))
        {
            return new(
                RescheduleCustomerBookingStatus.NotAvailable,
                "Pickups must be booked at least 48 hours ahead");
        }

        var slot = rules.Slots.SingleOrDefault(candidate =>
            string.Equals(candidate.Name, command.Slot, StringComparison.OrdinalIgnoreCase));
        if (slot is null)
        {
            return new(RescheduleCustomerBookingStatus.InvalidRequest)
            {
                Errors = new Dictionary<string, string[]>
                {
                    ["slot"] = ["Choose morning or afternoon"]
                }
            };
        }

        var previousStatus = booking.Status;
        booking.Reschedule(command.PickupDate, slot.Name);
        var history = new BookingStatusHistory(
            booking.Id,
            previousStatus,
            BookingStatus.Rescheduled,
            command.CustomerId,
            now);

        await bookingStore.SaveRescheduledStatusChangeAsync(
            booking,
            history,
            cancellationToken);
        return new(RescheduleCustomerBookingStatus.Rescheduled);
    }
}
