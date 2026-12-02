using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.Notifications;

public sealed class ResendBookingStatusNotificationService(
    KohiLinkIdentityDbContext dbContext,
    ResendEmailClient emailClient,
    BookingRules bookingRules,
    IOptions<EmailNotificationOptions> options,
    ILogger<ResendBookingStatusNotificationService> logger)
    : IBookingStatusNotificationService
{
    public async Task NotifyAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (!BookingStatusNotificationPolicy.ShouldNotify(booking.Status))
        {
            return;
        }

        var settings = options.Value;
        var recipientEmail = await dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == booking.CustomerId)
            .Select(user => user.Email)
            .SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(recipientEmail))
        {
            logger.LogError(
                "Booking status email for {BookingReference} was not sent because the customer email address is unavailable.",
                booking.Reference);
            return;
        }

        var plannedArrivalAt = booking.Status == BookingStatus.Assigned
            ? await dbContext.RouteStops
                .AsNoTracking()
                .Where(stop => stop.BookingId == booking.Id && stop.IsActive)
                .Select(stop => stop.PlannedArrivalAt)
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        if (booking.Status == BookingStatus.Failed
            && !IsFrontendBaseUrlValid(settings.FrontendBaseUrl))
        {
            logger.LogError(
                "Booking status email for {BookingReference} was not sent because the customer app URL is not configured.",
                booking.Reference);
            return;
        }

        var email = BookingStatusEmailFormatter.Format(
            booking,
            recipientEmail,
            plannedArrivalAt,
            bookingRules,
            settings.FrontendBaseUrl);
        await emailClient.SendAsync(email, booking.Reference, cancellationToken);
    }

    private static bool IsFrontendBaseUrlValid(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var baseUri)
        && baseUri.Scheme is "http" or "https";
}
