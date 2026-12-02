using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;

namespace KohiLink.Application.UnitTests.Bookings;

public sealed class BookingStatusNotificationPolicyTests
{
    [Theory]
    [InlineData(BookingStatus.Scheduled)]
    [InlineData(BookingStatus.Assigned)]
    [InlineData(BookingStatus.Collected)]
    [InlineData(BookingStatus.Failed)]
    [InlineData(BookingStatus.Cancelled)]
    public void ShouldNotify_RequestedStatus_ReturnsTrue(BookingStatus status)
    {
        Assert.True(BookingStatusNotificationPolicy.ShouldNotify(status));
    }

    [Theory]
    [InlineData(BookingStatus.EnRoute)]
    [InlineData(BookingStatus.Rescheduled)]
    [InlineData(BookingStatus.Requested)]
    public void ShouldNotify_OtherStatus_ReturnsFalse(BookingStatus status)
    {
        Assert.False(BookingStatusNotificationPolicy.ShouldNotify(status));
    }
}

public sealed class RecordingBookingStatusNotificationService : IBookingStatusNotificationService
{
    public List<Booking> Notifications { get; } = [];

    public Task NotifyAsync(Booking booking, CancellationToken cancellationToken)
    {
        Notifications.Add(booking);
        return Task.CompletedTask;
    }
}
