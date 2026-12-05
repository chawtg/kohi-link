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

    public async Task<IReadOnlyList<CoordinatorBookingStatusHistoryEntry>?> GetStatusHistoryAsync(
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        if (!await _dbContext.Bookings.AnyAsync(
                booking => booking.Id == bookingId,
                cancellationToken))
        {
            return null;
        }

        var history = await (
            from entry in _dbContext.BookingStatusHistory.AsNoTracking()
            join user in _dbContext.Users.AsNoTracking()
                on entry.ChangedById equals user.Id
            where entry.BookingId == bookingId
            orderby entry.ChangedAt
            select new
            {
                entry.Id,
                entry.FromStatus,
                entry.ToStatus,
                user.FullName,
                entry.ChangedAt,
                entry.Note
            }).ToArrayAsync(cancellationToken);

        return history.Select(entry => new CoordinatorBookingStatusHistoryEntry(
            entry.Id,
            BookingStatusNames.Format(entry.FromStatus),
            BookingStatusNames.Format(entry.ToStatus),
            entry.FullName,
            entry.ChangedAt,
            entry.Note)).ToArray();
    }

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

    public async Task SaveRescheduledStatusChangeAsync(
        Booking booking,
        BookingStatusHistory history,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var routeIds = await _dbContext.RouteStops
            .AsNoTracking()
            .Where(stop => stop.BookingId == booking.Id && stop.IsActive)
            .Select(stop => stop.RouteId)
            .ToArrayAsync(cancellationToken);
        if (routeIds.Length > 0)
        {
            await _dbContext.RouteStops
                .Where(stop => routeIds.Contains(stop.RouteId))
                .ExecuteUpdateAsync(
                    updates => updates.SetProperty(
                        stop => stop.SequenceNumber,
                        stop => -stop.SequenceNumber),
                    cancellationToken);
        }

        var routes = await _dbContext.Routes
            .Include(route => route.Stops)
            .Where(route => routeIds.Contains(route.Id))
            .ToArrayAsync(cancellationToken);
        foreach (var route in routes)
        {
            route.RemoveStop(booking.Id);
        }

        _dbContext.Bookings.Update(booking);
        await _dbContext.BookingStatusHistory.AddAsync(history, cancellationToken);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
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
                booking.Status,
                false,
                null,
                false,
                null,
                _dbContext.RouteStops
                    .Where(stop => stop.BookingId == booking.Id && stop.IsActive)
                    .Select(stop => stop.PlannedArrivalAt)
                    .SingleOrDefault()))
            .ToArrayAsync(cancellationToken);

    public async Task<CustomerBookingDetailData?> FindDetailsForCustomerAsync(
        string customerId,
        string reference,
        CancellationToken cancellationToken)
    {
        var booking = await _dbContext.Bookings
            .AsNoTracking()
            .Include(candidate => candidate.Items)
            .SingleOrDefaultAsync(
                candidate => candidate.CustomerId == customerId
                    && candidate.Reference == reference,
                cancellationToken);
        if (booking is null)
        {
            return null;
        }

        var plannedArrivalAt = await _dbContext.RouteStops
            .AsNoTracking()
            .Where(stop => stop.BookingId == booking.Id && stop.IsActive)
            .Select(stop => stop.PlannedArrivalAt)
            .SingleOrDefaultAsync(cancellationToken);

        return new CustomerBookingDetailData(booking, plannedArrivalAt);
    }
}
