using KohiLink.Domain.Routing;

namespace KohiLink.Domain.UnitTests;

public sealed class RouteTests
{
    [Fact]
    public void RemoveStop_ExistingBooking_RemovesStopAndRenumbersRemainingStops()
    {
        var route = new Route(
            "driver-1",
            new DateOnly(2026, 12, 10),
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var bookingIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        route.AddStops(bookingIds);

        var removed = route.RemoveStop(bookingIds[1]);

        Assert.True(removed);
        Assert.Collection(
            route.Stops.OrderBy(stop => stop.SequenceNumber),
            stop =>
            {
                Assert.Equal(bookingIds[0], stop.BookingId);
                Assert.Equal(1, stop.SequenceNumber);
            },
            stop =>
            {
                Assert.Equal(bookingIds[2], stop.BookingId);
                Assert.Equal(2, stop.SequenceNumber);
            });
        Assert.False(route.RemoveStop(bookingIds[1]));
    }
}
