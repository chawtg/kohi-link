using KohiLink.Domain.Bookings;
using KohiLink.Domain.Fleet;
using KohiLink.Domain.Routing;
using KohiLink.Infrastructure.Identity;
using KohiLink.Infrastructure.Routing;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace KohiLink.Infrastructure.UnitTests.Routing;

public sealed class EfManualRouteStoreTests
{
    [Fact]
    public async Task SaveRouteAsync_ReordersStopsWithUniqueSequenceIndex()
    {
        await using var database = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await database.StartAsync();
        var options = new DbContextOptionsBuilder<KohiLinkIdentityDbContext>()
            .UseNpgsql(database.GetConnectionString())
            .Options;

        await using var dbContext = new KohiLinkIdentityDbContext(options);
        await dbContext.Database.MigrateAsync();

        var user = new KohiLinkIdentityUser
        {
            Id = "route-test-user",
            UserName = "route-test-user",
            FullName = "Route Test User"
        };
        var vehicle = new Vehicle("TEST-001", 100m, 10m);
        dbContext.Users.Add(user);
        dbContext.Vehicles.Add(vehicle);
        await dbContext.SaveChangesAsync();

        var bookings = Enumerable.Range(1, 4)
            .Select(index => new Booking(
                $"KL-TEST{index:D4}",
                user.Id,
                "1 Queen Street, Auckland",
                null,
                "Auckland Central",
                -36.8485,
                174.7633,
                new DateOnly(2026, 12, 12),
                "Morning",
                "+64210000000",
                DateTimeOffset.UtcNow,
                []))
            .ToArray();
        var route = new Route(user.Id, new DateOnly(2026, 12, 12), vehicle.Id, DateTimeOffset.UtcNow);
        route.AddStops(bookings.Select(booking => booking.Id));
        dbContext.Bookings.AddRange(bookings);
        dbContext.Routes.Add(route);
        await dbContext.SaveChangesAsync();

        await dbContext.RouteStops
            .Where(stop => stop.RouteId == route.Id)
            .ExecuteUpdateAsync(updates => updates.SetProperty(
                stop => stop.SequenceNumber,
                stop => -stop.SequenceNumber));
        dbContext.ChangeTracker.Clear();

        var orderedBookingIds = bookings
            .Select(booking => booking.Id)
            .Skip(1)
            .Append(bookings[0].Id)
            .ToArray();
        var store = new EfManualRouteStore(dbContext);
        var routeToReorder = await store.FindRouteForUpdateAsync(route.Id, CancellationToken.None);

        Assert.NotNull(routeToReorder);
        Assert.True(routeToReorder.SetStopOrder(orderedBookingIds));
        await store.SaveRouteAsync(routeToReorder, CancellationToken.None);

        dbContext.ChangeTracker.Clear();
        var savedBookingIds = await dbContext.RouteStops
            .AsNoTracking()
            .Where(stop => stop.RouteId == route.Id)
            .OrderBy(stop => stop.SequenceNumber)
            .Select(stop => stop.BookingId)
            .ToArrayAsync();

        Assert.Equal(orderedBookingIds, savedBookingIds);
    }
}
