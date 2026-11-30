using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Identity;

namespace KohiLink.Infrastructure.Bookings;

public sealed class EfBookingStore(KohiLinkIdentityDbContext dbContext) : IBookingStore
{
    public async Task SaveAsync(Booking booking, CancellationToken cancellationToken)
    {
        await dbContext.Bookings.AddAsync(booking, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
