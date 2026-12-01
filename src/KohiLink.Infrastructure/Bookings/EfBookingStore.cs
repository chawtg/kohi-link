using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace KohiLink.Infrastructure.Bookings;

public sealed class EfBookingStore(KohiLinkIdentityDbContext dbContext) :
    IBookingStore,
    ICoordinatorBookingStore
public sealed class EfBookingStore(KohiLinkIdentityDbContext dbContext) : IBookingStore, ICustomerBookingReader
{
    public async Task SaveAsync(Booking booking, CancellationToken cancellationToken)
    {
        await dbContext.Bookings.AddAsync(booking, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Booking>> ListAsync(
        BookingStatus? status,
        DateOnly? pickupDate,
        string? suburb,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Bookings.AsNoTracking().AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(booking => booking.Status == status.Value);
        }

        if (pickupDate.HasValue)
        {
            query = query.Where(booking => booking.PickupDate == pickupDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(suburb))
        {
            var normalizedSuburb = suburb.ToLower();
            query = query.Where(booking => booking.Suburb.ToLower() == normalizedSuburb);
        }

        return await query
            .OrderBy(booking => booking.PickupDate)
            .ThenBy(booking => booking.Reference)
            .ToListAsync(cancellationToken);
    }

    public Task<Booking?> FindByIdAsync(Guid bookingId, CancellationToken cancellationToken) =>
        dbContext.Bookings
            .Include(booking => booking.Items)
            .SingleOrDefaultAsync(booking => booking.Id == bookingId, cancellationToken);

    public async Task SaveStatusChangeAsync(
        Booking booking,
        BookingStatusHistory history,
        CancellationToken cancellationToken)
    {
        dbContext.Bookings.Update(booking);
        await dbContext.BookingStatusHistory.AddAsync(history, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new BookingConcurrencyException(
                "This pickup was changed by someone else. Reload and try again.",
                exception);
        }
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
