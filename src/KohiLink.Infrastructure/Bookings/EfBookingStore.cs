using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace KohiLink.Infrastructure.Bookings;

public sealed class EfBookingStore :
    IBookingStore,
    ICoordinatorBookingStore,
    ICustomerBookingReader,
    ICustomerBookingStore
{
    private readonly KohiLinkIdentityDbContext _dbContext;

    public EfBookingStore(KohiLinkIdentityDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task SaveAsync(Booking booking, CancellationToken cancellationToken)
    {
        await _dbContext.Bookings.AddAsync(booking, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Booking>> ListAsync(
        BookingStatus? status,
        DateOnly? pickupDate,
        string? suburb,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Bookings.AsNoTracking().AsQueryable();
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
        _dbContext.Bookings
            .Include(booking => booking.Items)
            .SingleOrDefaultAsync(booking => booking.Id == bookingId, cancellationToken);

    public Task<Booking?> FindForCustomerByReferenceAsync(
        string customerId,
        string reference,
        CancellationToken cancellationToken) =>
        _dbContext.Bookings.SingleOrDefaultAsync(
            booking => booking.CustomerId == customerId && booking.Reference == reference,
            cancellationToken);

    public async Task SaveStatusChangeAsync(
        Booking booking,
        BookingStatusHistory history,
        CancellationToken cancellationToken)
    {
        _dbContext.Bookings.Update(booking);
        await _dbContext.BookingStatusHistory.AddAsync(history, cancellationToken);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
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
        await _dbContext.Bookings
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
