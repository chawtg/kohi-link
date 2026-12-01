using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

public sealed record CustomerBookingSummary(
    string Reference,
    DateOnly PickupDate,
    string Slot,
    BookingStatus Status);

public interface ICustomerBookingReader
{
    Task<IReadOnlyList<CustomerBookingSummary>> ListForCustomerAsync(
        string customerId,
        CancellationToken cancellationToken);
}

public sealed class ListCustomerBookingsHandler(ICustomerBookingReader bookingReader)
{
    public Task<IReadOnlyList<CustomerBookingSummary>> HandleAsync(
        string customerId,
        CancellationToken cancellationToken) =>
        bookingReader.ListForCustomerAsync(customerId, cancellationToken);
}
