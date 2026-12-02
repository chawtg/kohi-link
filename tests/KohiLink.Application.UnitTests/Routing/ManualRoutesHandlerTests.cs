using KohiLink.Application.Routing;
using KohiLink.Application.UnitTests.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Fleet;
using KohiLink.Domain.Routing;

namespace KohiLink.Application.UnitTests.Routing;

public sealed class ManualRoutesHandlerTests
{
    private static readonly DateOnly PickupDate = new(2026, 12, 15);
    private static readonly DateTimeOffset Now =
        new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Assign_ThreeScheduledPickups_SavesAssignedStatusAndOrder()
    {
        Booking[] bookings = [
            CreateBooking("KL-00000001"),
            CreateBooking("KL-00000002"),
            CreateBooking("KL-00000003")
        ];
        var store = CreateStore(bookings);
        var notifications = new RecordingBookingStatusNotificationService();
        var result = await CreateAssignHandler(store, notifications).HandleAsync(
            new AssignManualRouteCommand(
                "driver-1",
                PickupDate,
                [bookings[2].Id, bookings[0].Id, bookings[1].Id],
                "coordinator-1"),
            CancellationToken.None);

        Assert.Equal(AssignManualRouteStatus.Assigned, result.Status);
        Assert.All(bookings, booking => Assert.Equal(BookingStatus.Assigned, booking.Status));
        Assert.Collection(
            store.SavedRoute!.Stops.OrderBy(stop => stop.SequenceNumber),
            stop => Assert.Equal(bookings[2].Id, stop.BookingId),
            stop => Assert.Equal(bookings[0].Id, stop.BookingId),
            stop => Assert.Equal(bookings[1].Id, stop.BookingId));
        Assert.Equal(3, store.SavedHistory.Count);
        Assert.Equal(3, notifications.Notifications.Count);
        Assert.All(notifications.Notifications, booking =>
            Assert.Equal(BookingStatus.Assigned, booking.Status));
        Assert.All(store.SavedHistory, history =>
        {
            Assert.Equal(BookingStatus.Scheduled, history.FromStatus);
            Assert.Equal(BookingStatus.Assigned, history.ToStatus);
            Assert.Equal("coordinator-1", history.ChangedById);
            Assert.Equal(Now, history.ChangedAt);
        });
    }

    [Fact]
    public async Task Assign_MissingBookingIds_ReturnsValidationError()
    {
        var store = CreateStore([]);
        var result = await CreateAssignHandler(store).HandleAsync(
            new AssignManualRouteCommand("driver-1", PickupDate, null, "coordinator-1"),
            CancellationToken.None);

        Assert.Equal(AssignManualRouteStatus.InvalidPickups, result.Status);
        Assert.Equal(
            "Choose one or more distinct scheduled pickups.",
            result.Errors!["bookingIds"][0]);
    }

    [Fact]
    public async Task Assign_ExceedsWeightAndVolume_ReturnsEachOverage()
    {
        Booking[] bookings = [
            CreateBooking("KL-00000001", weightKg: 6m),
            CreateBooking("KL-00000002", weightKg: 6m),
            CreateBooking("KL-00000003", weightKg: 6m)
        ];
        var store = CreateStore(bookings, maxLoadKg: 10m, maxVolumeM3: 0.01m);
        var result = await CreateAssignHandler(store).HandleAsync(
            new AssignManualRouteCommand(
                "driver-1",
                PickupDate,
                bookings.Select(booking => booking.Id).ToArray(),
                "coordinator-1"),
            CancellationToken.None);

        Assert.Equal(AssignManualRouteStatus.OverCapacity, result.Status);
        Assert.Equal(
            "Vehicle capacity exceeded by 8 kg and 0.008 m³.",
            result.Errors!["bookingIds"][0]);
        Assert.Null(store.SavedRoute);
        Assert.All(bookings, booking => Assert.Equal(BookingStatus.Scheduled, booking.Status));
    }

    [Theory]
    [InlineData(BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Assigned)]
    public async Task Assign_CancelledOrAlreadyAssignedPickup_IsRejected(BookingStatus status)
    {
        var booking = CreateBooking("KL-00000001", status: status);
        var store = CreateStore([booking]);
        var result = await CreateAssignHandler(store).HandleAsync(
            new AssignManualRouteCommand(
                "driver-1",
                PickupDate,
                [booking.Id],
                "coordinator-1"),
            CancellationToken.None);

        Assert.Equal(AssignManualRouteStatus.InvalidPickups, result.Status);
        Assert.Equal(
            "Only Scheduled pickups for the selected date can be assigned.",
            result.Errors!["bookingIds"][0]);
        Assert.Null(store.SavedRoute);
    }

    [Fact]
    public async Task Assign_DriverDoesNotWorkOnPickupDate_IsRejected()
    {
        var booking = CreateBooking("KL-00000001");
        var store = CreateStore([booking]);
        store.Shift = null;
        var result = await CreateAssignHandler(store).HandleAsync(
            new AssignManualRouteCommand(
                "driver-1",
                PickupDate,
                [booking.Id],
                "coordinator-1"),
            CancellationToken.None);

        Assert.Equal(AssignManualRouteStatus.Conflict, result.Status);
        Assert.Equal(
            "The selected driver is not working on the pickup date with an available vehicle.",
            result.Errors!["driverId"][0]);
        Assert.Null(store.SavedRoute);
    }

    [Fact]
    public async Task Assign_ToExistingRoute_AppendsStopsAfterCheckingCurrentLoad()
    {
        var existingBooking = CreateBooking("KL-00000001", status: BookingStatus.Assigned);
        var newBooking = CreateBooking("KL-00000002");
        var store = CreateStore([newBooking]);
        var route = new Route("driver-1", PickupDate, store.Vehicle!.Id, Now);
        route.AddStops([existingBooking.Id]);
        store.ExistingRoute = route;
        store.ExistingBookings = [existingBooking];

        var result = await CreateAssignHandler(store).HandleAsync(
            new AssignManualRouteCommand(
                "driver-1",
                PickupDate,
                [newBooking.Id],
                "coordinator-1"),
            CancellationToken.None);

        Assert.Equal(AssignManualRouteStatus.Assigned, result.Status);
        Assert.Same(route, store.SavedRoute);
        Assert.Collection(
            route.Stops.OrderBy(stop => stop.SequenceNumber),
            stop => Assert.Equal(existingBooking.Id, stop.BookingId),
            stop => Assert.Equal(newBooking.Id, stop.BookingId));
        Assert.Equal(BookingStatus.Assigned, newBooking.Status);
    }

    [Fact]
    public async Task Reorder_ExistingRoute_SavesRequestedStopOrder()
    {
        var route = new Route("driver-1", PickupDate, Guid.NewGuid(), Now);
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var thirdId = Guid.NewGuid();
        route.AddStops([firstId, secondId, thirdId]);
        var store = CreateStore([]);
        store.RouteToUpdate = route;

        var result = await new ReorderManualRouteHandler(store).HandleAsync(
            new ReorderManualRouteCommand(route.Id, [thirdId, firstId, secondId]),
            CancellationToken.None);

        Assert.Equal(ReorderManualRouteStatus.Saved, result);
        Assert.Collection(
            route.Stops.OrderBy(stop => stop.SequenceNumber),
            stop => Assert.Equal(thirdId, stop.BookingId),
            stop => Assert.Equal(firstId, stop.BookingId),
            stop => Assert.Equal(secondId, stop.BookingId));
        Assert.Same(route, store.SavedRoute);
    }

    [Fact]
    public async Task Reorder_OrderMissingRouteStop_IsRejectedWithoutSaving()
    {
        var route = new Route("driver-1", PickupDate, Guid.NewGuid(), Now);
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        route.AddStops([firstId, secondId]);
        var store = CreateStore([]);
        store.RouteToUpdate = route;

        var result = await new ReorderManualRouteHandler(store).HandleAsync(
            new ReorderManualRouteCommand(route.Id, [firstId]),
            CancellationToken.None);

        Assert.Equal(ReorderManualRouteStatus.InvalidOrder, result);
        Assert.Null(store.SavedRoute);
        Assert.Equal([firstId, secondId], route.Stops.OrderBy(stop => stop.SequenceNumber)
            .Select(stop => stop.BookingId));
    }

    [Fact]
    public async Task Reorder_MissingBookingIds_IsRejected()
    {
        var store = CreateStore([]);
        var result = await new ReorderManualRouteHandler(store).HandleAsync(
            new ReorderManualRouteCommand(Guid.NewGuid(), null),
            CancellationToken.None);

        Assert.Equal(ReorderManualRouteStatus.InvalidOrder, result);
    }

    [Fact]
    public async Task Start_AssignedStop_RecordsEnRouteStatusAndTime()
    {
        var (store, booking, stop) = CreateDriverStop(BookingStatus.Assigned);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Start),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.Succeeded, result);
        Assert.Equal(BookingStatus.EnRoute, booking.Status);
        var history = Assert.Single(store.SavedDriverStopHistory);
        Assert.Equal(BookingStatus.Assigned, history.FromStatus);
        Assert.Equal(BookingStatus.EnRoute, history.ToStatus);
        Assert.Equal("driver-1", history.ChangedById);
        Assert.Equal(Now, history.ChangedAt);
        Assert.Same(stop, store.SavedDriverStop!.Stop);
    }

    [Fact]
    public async Task Arrive_EnRouteStop_RecordsTimeWithoutChangingStatus()
    {
        var (store, booking, stop) = CreateDriverStop(BookingStatus.EnRoute);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Arrive),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.Succeeded, result);
        Assert.Equal(BookingStatus.EnRoute, booking.Status);
        Assert.Equal(Now, stop.ArrivedAt);
        Assert.Empty(store.SavedDriverStopHistory);
        Assert.NotNull(store.SavedDriverStop);
    }

    [Fact]
    public async Task Collect_EnRouteStop_RecordsCollectedStatusAndTime()
    {
        var (store, booking, _) = CreateDriverStop(BookingStatus.EnRoute);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Collect),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.Succeeded, result);
        Assert.Equal(BookingStatus.Collected, booking.Status);
        var history = Assert.Single(store.SavedDriverStopHistory);
        Assert.Equal(BookingStatus.EnRoute, history.FromStatus);
        Assert.Equal(BookingStatus.Collected, history.ToStatus);
        Assert.Equal(Now, history.ChangedAt);
    }

    [Fact]
    public async Task Collect_AssignedStop_IsRejectedWithoutChangingStatus()
    {
        var (store, booking, _) = CreateDriverStop(BookingStatus.Assigned);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Collect),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.InvalidTransition, result);
        Assert.Equal(BookingStatus.Assigned, booking.Status);
        Assert.Null(store.SavedDriverStop);
        Assert.Empty(store.SavedDriverStopHistory);
    }

    [Theory]
    [InlineData(BookingStatus.Collected, DriverStopAction.Start)]
    [InlineData(BookingStatus.Collected, DriverStopAction.Arrive)]
    [InlineData(BookingStatus.Failed, DriverStopAction.Start)]
    [InlineData(BookingStatus.Failed, DriverStopAction.Arrive)]
    [InlineData(BookingStatus.Failed, DriverStopAction.Collect)]
    public async Task Update_FinalStopStatus_IsRejected(
        BookingStatus status,
        DriverStopAction action)
    {
        var (store, booking, _) = CreateDriverStop(status);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, action),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.InvalidTransition, result);
        Assert.Equal(status, booking.Status);
        Assert.Null(store.SavedDriverStop);
    }

    [Fact]
    public async Task Arrive_AlreadyArrivedStop_IsIdempotentWithoutReplacingTime()
    {
        var (store, booking, stop) = CreateDriverStop(BookingStatus.EnRoute);
        stop.RecordArrival(Now.AddMinutes(-5));

        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Arrive),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.Succeeded, result);
        Assert.Equal(Now.AddMinutes(-5), stop.ArrivedAt);
        Assert.Null(store.SavedDriverStop);
    }

    [Fact]
    public async Task Start_AlreadyEnRouteStop_IsIdempotentWithoutAddingHistory()
    {
        var (store, booking, _) = CreateDriverStop(BookingStatus.EnRoute);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Start),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.Succeeded, result);
        Assert.Equal(BookingStatus.EnRoute, booking.Status);
        Assert.Null(store.SavedDriverStop);
        Assert.Empty(store.SavedDriverStopHistory);
    }

    [Fact]
    public async Task Collect_AlreadyCollectedStop_IsIdempotentWithoutAddingHistory()
    {
        var (store, booking, _) = CreateDriverStop(BookingStatus.Collected);
        var result = await CreateDriverStopHandler(store).HandleAsync(
            new UpdateDriverStopCommand("driver-1", PickupDate, booking.Id, DriverStopAction.Collect),
            CancellationToken.None);

        Assert.Equal(UpdateDriverStopStatus.Succeeded, result);
        Assert.Equal(BookingStatus.Collected, booking.Status);
        Assert.Null(store.SavedDriverStop);
        Assert.Empty(store.SavedDriverStopHistory);
    }

    private static AssignManualRouteHandler CreateAssignHandler(
        RecordingManualRouteStore store,
        RecordingBookingStatusNotificationService? notifications = null) =>
        new(store, notifications ?? new(), new FixedTimeProvider(Now));

    private static UpdateDriverStopHandler CreateDriverStopHandler(
        RecordingManualRouteStore store) =>
        new(store, new RecordingBookingStatusNotificationService(), new FixedTimeProvider(Now));

    private static (RecordingManualRouteStore Store, Booking Booking, RouteStop Stop)
        CreateDriverStop(BookingStatus status)
    {
        var booking = CreateBooking("KL-DRIVER01");
        booking.ChangeStatus(BookingStatus.Assigned);
        if (status is BookingStatus.EnRoute or BookingStatus.Collected or BookingStatus.Failed)
        {
            booking.ChangeStatus(BookingStatus.EnRoute);
        }

        if (status == BookingStatus.Collected)
        {
            booking.ChangeStatus(status);
        }
        else if (status == BookingStatus.Failed)
        {
            booking.MarkFailed(PickupFailureReason.CustomerNotAvailable, null);
        }

        var store = CreateStore([booking]);
        var route = new Route("driver-1", PickupDate, store.Vehicle!.Id, Now);
        route.AddStops([booking.Id]);
        var stop = Assert.Single(route.Stops);
        store.DriverStopToUpdate = new(stop, booking);
        return (store, booking, stop);
    }

    private static RecordingManualRouteStore CreateStore(
        IReadOnlyList<Booking> bookings,
        decimal maxLoadKg = 100m,
        decimal maxVolumeM3 = 1m)
    {
        var vehicle = new Vehicle("ABC123", maxLoadKg, maxVolumeM3);
        var store = new RecordingManualRouteStore
        {
            SelectedBookings = bookings,
            Vehicle = vehicle,
            Shift = new DriverShift(
                "driver-1",
                PickupDate,
                new TimeOnly(9, 0),
                new TimeOnly(17, 0),
                vehicle.Id)
        };
        return store;
    }

    private static Booking CreateBooking(
        string reference,
        decimal weightKg = 1m,
        BookingStatus status = BookingStatus.Scheduled)
    {
        var booking = new Booking(
            reference,
            "customer-1",
            "12 Queen Street, Auckland",
            null,
            "Auckland Central",
            -36.8485,
            174.7633,
            PickupDate,
            "Morning",
            "+64210000000",
            Now,
            [new BookingItem("Small", weightKg, 30, 20, 10)]);
        if (status is BookingStatus.Scheduled or BookingStatus.Assigned or BookingStatus.Cancelled)
        {
            booking.ChangeStatus(BookingStatus.Scheduled);
        }

        if (status == BookingStatus.Assigned)
        {
            booking.ChangeStatus(BookingStatus.Assigned);
        }
        else if (status == BookingStatus.Cancelled)
        {
            booking.ChangeStatus(BookingStatus.Cancelled);
        }

        return booking;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingManualRouteStore : IManualRouteStore
    {
        public DriverShift? Shift { get; set; }
        public Vehicle? Vehicle { get; set; }
        public Route? ExistingRoute { get; set; }
        public IReadOnlyList<Booking> SelectedBookings { get; set; } = [];
        public IReadOnlyList<Booking> ExistingBookings { get; set; } = [];
        public Route? RouteToUpdate { get; set; }
        public Route? SavedRoute { get; private set; }
        public IReadOnlyList<BookingStatusHistory> SavedHistory { get; private set; } = [];
        public DriverStopUpdateData? DriverStopToUpdate { get; set; }
        public DriverStopUpdateData? SavedDriverStop { get; private set; }
        public List<BookingStatusHistory> SavedDriverStopHistory { get; } = [];

        public Task<IReadOnlyList<Booking>> ListScheduledPickupsAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Booking>>(SelectedBookings
                .Where(booking =>
                    booking.PickupDate == pickupDate && booking.Status == BookingStatus.Scheduled)
                .ToArray());

        public Task<IReadOnlyList<ManualRouteDriverOption>> ListWorkingDriversAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ManualRouteDriverOption>>([]);

        public Task<IReadOnlyList<ManualRouteView>> ListRoutesForDateAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ManualRouteView>>([]);

        public Task<ManualRouteView?> GetDriverRouteAsync(
            string driverId,
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult<ManualRouteView?>(null);

        public Task<ManualRouteAssignmentData> GetAssignmentDataAsync(
            string driverId,
            DateOnly pickupDate,
            IReadOnlyCollection<Guid> bookingIds,
            CancellationToken cancellationToken) =>
            Task.FromResult(new ManualRouteAssignmentData(
                Shift,
                Vehicle,
                ExistingRoute,
                SelectedBookings.Where(booking => bookingIds.Contains(booking.Id)).ToArray(),
                ExistingBookings));

        public Task<Route?> FindRouteForUpdateAsync(
            Guid routeId,
            CancellationToken cancellationToken) =>
            Task.FromResult(RouteToUpdate?.Id == routeId ? RouteToUpdate : null);

        public Task SaveAssignmentAsync(
            Route route,
            IReadOnlyList<BookingStatusHistory> history,
            CancellationToken cancellationToken)
        {
            SavedRoute = route;
            SavedHistory = history;
            return Task.CompletedTask;
        }

        public Task SaveRouteAsync(Route route, CancellationToken cancellationToken)
        {
            SavedRoute = route;
            return Task.CompletedTask;
        }

        public Task<RouteApprovalData?> GetRouteApprovalDataAsync(
            Guid routeId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RouteApprovalData?>(
                RouteToUpdate?.Id == routeId && Vehicle is not null
                    ? new(RouteToUpdate, Vehicle, SelectedBookings)
                    : null);

        public Task SaveApprovedRouteAsync(
            Route route,
            IReadOnlyList<BookingStatusHistory> history,
            CancellationToken cancellationToken)
        {
            SavedRoute = route;
            SavedHistory = history;
            return Task.CompletedTask;
        }

        public Task<DriverStopUpdateData?> GetDriverStopForUpdateAsync(
            string driverId,
            DateOnly pickupDate,
            Guid bookingId,
            CancellationToken cancellationToken) =>
            Task.FromResult<DriverStopUpdateData?>(
                DriverStopToUpdate?.Booking.Id == bookingId ? DriverStopToUpdate : null);

        public Task SaveDriverStopAsync(
            DriverStopUpdateData data,
            BookingStatusHistory? history,
            CancellationToken cancellationToken)
        {
            SavedDriverStop = data;
            if (history is not null)
            {
                SavedDriverStopHistory.Add(history);
            }

            return Task.CompletedTask;
        }
    }
}
