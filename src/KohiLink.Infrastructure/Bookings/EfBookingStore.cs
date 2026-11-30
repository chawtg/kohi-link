using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace KohiLink.Infrastructure.Bookings;

public sealed class EfBookingStore(KohiLinkIdentityDbContext dbContext) : IBookingStore, ICustomerBookingReader
{
    public async Task SaveAsync(Booking booking, CancellationToken cancellationToken)
    {
        await dbContext.Bookings.AddAsync(booking, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerBookingSummary>> ListForCustomerAsync(
        string customerId,
        CancellationToken cancellationToken) =>
        await dbContext.Bookings
            .AsNoTracking()
            .Where(booking => booking.CustomerId == customerId)
            .OrderByDescending(booking => booking.CreatedAt)
            .ThenByDescending(booking => booking.Id)
            .Select(booking => new CustomerBookingSummary(
                booking.Reference,
                booking.PickupDate,
                booking.Slot,
                booking.Status))
            .ToArrayAsync(cancellationToken);
}
