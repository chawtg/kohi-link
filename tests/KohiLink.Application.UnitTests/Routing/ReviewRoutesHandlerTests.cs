using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Application.UnitTests.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;

namespace KohiLink.Application.UnitTests.Routing;

public sealed class ReviewRoutesHandlerTests
{
    private static readonly DateOnly PickupDate = new(2026, 12, 15);
    private static readonly DateTimeOffset Now =
        new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Approve_ValidDraftRoute_AssignsPickupsAndRecordsHistory()
    {
        var booking = CreateBooking("KL-REVIEW01", 4m);
        var unassignedBooking = CreateBooking("KL-REVIEW06", 2m);
        var route = CreateDraftRoute("driver-1", Guid.NewGuid(), [booking]);
        var store = new RecordingManualRouteStore(route, [booking], 5m, 0.01m);
        var notifications = new RecordingBookingStatusNotificationService();

        var result = await new ApproveRouteHandler(
                store,
                notifications,
                new FixedTimeProvider(Now))
            .HandleAsync(new ApproveRouteCommand(route.Id, "coordinator-1"), CancellationToken.None);

        Assert.Equal(ApproveRouteStatus.Approved, result.Status);
        Assert.Equal(RouteStatus.Approved, route.Status);
        Assert.Equal(BookingStatus.Assigned, booking.Status);
        var history = Assert.Single(store.History);
        Assert.Equal(BookingStatus.Scheduled, history.FromStatus);
        Assert.Equal(BookingStatus.Assigned, history.ToStatus);
        Assert.Equal("coordinator-1", history.ChangedById);
        Assert.Equal(Now, history.ChangedAt);
        Assert.Equal(BookingStatus.Scheduled, unassignedBooking.Status);
        Assert.Same(booking, Assert.Single(notifications.Notifications));
    }

    [Fact]
    public async Task Approve_OverCapacityRoute_BlocksApprovalAndReportsExcess()
    {
        var booking = CreateBooking("KL-REVIEW02", 7m);
        var route = CreateDraftRoute("driver-1", Guid.NewGuid(), [booking]);
        var store = new RecordingManualRouteStore(route, [booking], 5m, 0.0001m);

        var result = await new ApproveRouteHandler(
                store,
                new RecordingBookingStatusNotificationService(),
                new FixedTimeProvider(Now))
            .HandleAsync(new ApproveRouteCommand(route.Id, "coordinator-1"), CancellationToken.None);

        Assert.Equal(ApproveRouteStatus.OverCapacity, result.Status);
        Assert.Equal(
            "Vehicle capacity exceeded by 2 kg and 0.0059 m³.",
            result.Errors!["routeId"][0]);
        Assert.Equal(RouteStatus.Draft, route.Status);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
        Assert.Empty(store.History);
    }

    [Fact]
    public async Task Move_StopBetweenDraftRoutes_ReplansBothRoutesAndUpdatesTimes()
    {
        var movedPickup = CreateBooking("KL-MOVE01", 2m);
        var sourcePickup = CreateBooking("KL-MOVE02", 3m);
        var targetPickup = CreateBooking("KL-MOVE03", 4m);
        var source = CreateDraftRoute("driver-1", Guid.NewGuid(), [movedPickup, sourcePickup]);
        var target = CreateDraftRoute("driver-2", Guid.NewGuid(), [targetPickup]);
        var run = CreateCompletedRun([]);
        var drivers = new[]
        {
            CreateDriver("driver-1", source.VehicleId),
            CreateDriver("driver-2", target.VehicleId)
        };
        var store = new RecordingSuggestionStore(
            run,
            [source, target],
            drivers,
            [movedPickup, sourcePickup, targetPickup]);
        var planner = new RecordingPlanner(input =>
        {
            var plans = input.Vehicles.Select(vehicle =>
            {
                var assignedIds = vehicle.Id == 1
                    ? new[] { movedPickup.Id, targetPickup.Id }
                    : new[] { sourcePickup.Id };
                var stops = input.Pickups
                    .Where(pickup => assignedIds.Contains(pickup.BookingId))
                    .Select(pickup => new RoutePlanStop(pickup.Id, 33_000, 0))
                    .ToArray();
                return new RoutePlanRoute(vehicle.Id, 32_400, vehicle.Id * 600, 0, stops);
            }).ToArray();
            return new RoutePlanResult(plans, []);
        });

        var result = await CreateMoveHandler(store, planner).HandleAsync(
            new MoveSuggestedStopCommand(run.Id, movedPickup.Id, source.Id, target.Id),
            CancellationToken.None);

        Assert.Equal(MoveSuggestedStopStatus.Moved, result.Status);
        Assert.Equal(1, planner.CallCount);
        Assert.Equal(2, planner.Input!.Vehicles.Count);
        Assert.DoesNotContain(source.Stops, stop => stop.BookingId == movedPickup.Id);
        Assert.Contains(target.Stops, stop => stop.BookingId == movedPickup.Id);
        Assert.Equal(600, target.TotalTravelTimeSeconds);
        Assert.Equal(1_200, source.TotalTravelTimeSeconds);
        Assert.Same(source, Assert.Single(store.SavedRoutes, route => route.Id == source.Id));
        Assert.Same(target, Assert.Single(store.SavedRoutes, route => route.Id == target.Id));
    }

    [Fact]
    public async Task Move_UnassignedPickupToDraftRoute_RemovesItFromUnassignedList()
    {
        var unassigned = CreateBooking("KL-MOVE04", 2m);
        var existingPickup = CreateBooking("KL-MOVE05", 3m);
        var target = CreateDraftRoute("driver-1", Guid.NewGuid(), [existingPickup]);
        var run = CreateCompletedRun([new RoutePlanningUnassigned(unassigned.Id, "Over capacity")]);
        var driver = CreateDriver("driver-1", target.VehicleId);
        var store = new RecordingSuggestionStore(
            run,
            [target],
            [driver],
            [unassigned, existingPickup]);
        var planner = new RecordingPlanner(input =>
        {
            var stops = input.Pickups.Select(pickup =>
                new RoutePlanStop(pickup.Id, 33_000, 0)).ToArray();
            return new(
                [new RoutePlanRoute(input.Vehicles[0].Id, 32_400, 900, 0, stops)],
                []);
        });

        var result = await CreateMoveHandler(store, planner).HandleAsync(
            new MoveSuggestedStopCommand(run.Id, unassigned.Id, null, target.Id),
            CancellationToken.None);

        Assert.Equal(MoveSuggestedStopStatus.Moved, result.Status);
        Assert.Contains(target.Stops, stop => stop.BookingId == unassigned.Id);
        Assert.Empty(Assert.IsType<CoordinatorRouteSuggestion>(result.Suggestion).Unassigned);
    }

    private static MoveSuggestedStopHandler CreateMoveHandler(
        RecordingSuggestionStore store,
        IRoutePlanner planner) =>
        new(
            store,
            planner,
            new BookingRules
            {
                Slots =
                [
                    new BookingSlotRule { Name = "Morning", Start = "09:00", End = "13:00" },
                    new BookingSlotRule { Name = "Afternoon", Start = "13:00", End = "17:00" }
                ]
            },
            new RoutePlanningRules(),
            new FixedTimeProvider(Now));

    private static Booking CreateBooking(string reference, decimal weightKg)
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
        booking.ChangeStatus(BookingStatus.Scheduled);
        return booking;
    }

    private static Route CreateDraftRoute(
        string driverId,
        Guid vehicleId,
        IReadOnlyList<Booking> bookings) =>
        Route.CreateDraft(
            driverId,
            PickupDate,
            vehicleId,
            Now,
            Now.AddHours(9),
            3_600,
            0,
            bookings.Select((booking, index) => new PlannedRouteStop(
                booking.Id,
                Now.AddHours(10).AddMinutes(index),
                0)));

    private static RoutePlanningDriver CreateDriver(string driverId, Guid vehicleId) =>
        new(
            driverId,
            driverId,
            vehicleId,
            "VAN",
            100m,
            1m,
            new TimeOnly(9, 0),
            new TimeOnly(17, 0));

    private static RoutePlanningRun CreateCompletedRun(
        IReadOnlyList<RoutePlanningUnassigned> unassigned)
    {
        var run = new RoutePlanningRun(PickupDate, Now);
        run.Complete(unassigned);
        return run;
    }

    private sealed class RecordingManualRouteStore(
        Route route,
        IReadOnlyList<Booking> pickups,
        decimal maxLoadKg,
        decimal cargoVolumeM3) : IManualRouteStore
    {
        public List<BookingStatusHistory> History { get; } = [];

        public Task<RouteApprovalData?> GetRouteApprovalDataAsync(
            Guid routeId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RouteApprovalData?>(
                route.Id == routeId
                    ? new(route, new KohiLink.Domain.Fleet.Vehicle("VAN", maxLoadKg, cargoVolumeM3), pickups)
                    : null);

        public Task SaveApprovedRouteAsync(
            Route savedRoute,
            IReadOnlyList<BookingStatusHistory> history,
            CancellationToken cancellationToken)
        {
            History.AddRange(history);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Booking>> ListScheduledPickupsAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ManualRouteDriverOption>> ListWorkingDriversAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ManualRouteView>> ListRoutesForDateAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ManualRouteView?> GetDriverRouteAsync(
            string driverId,
            DateOnly pickupDate,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ManualRouteAssignmentData> GetAssignmentDataAsync(
            string driverId,
            DateOnly pickupDate,
            IReadOnlyCollection<Guid> bookingIds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Route?> FindRouteForUpdateAsync(
            Guid routeId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveAssignmentAsync(
            Route savedRoute,
            IReadOnlyList<BookingStatusHistory> history,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveRouteAsync(
            Route savedRoute,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DriverStopUpdateData?> GetDriverStopForUpdateAsync(
            string driverId,
            DateOnly pickupDate,
            Guid bookingId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveDriverStopAsync(
            DriverStopUpdateData data,
            BookingStatusHistory? history,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class RecordingSuggestionStore(
        RoutePlanningRun planningRun,
        IReadOnlyList<Route> routes,
        IReadOnlyList<RoutePlanningDriver> drivers,
        IReadOnlyList<Booking> pickups) : IRouteSuggestionStore
    {
        public IReadOnlyList<Route> SavedRoutes { get; private set; } = [];
        public CoordinatorRouteSuggestion? Suggestion { get; private set; }

        public Task<RouteSuggestionEditData?> GetSuggestionForEditAsync(
            Guid planningRunId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RouteSuggestionEditData?>(
                planningRunId == planningRun.Id
                    ? new(planningRun, routes, drivers, pickups)
                    : null);

        public Task<bool> TryStartPlanningRunAsync(
            RoutePlanningRun newRun,
            int dailyRequestLimit,
            CancellationToken cancellationToken) => Task.FromResult(true);

        public Task SaveEditedSuggestionAsync(
            Guid previousPlanningRunId,
            RoutePlanningRun newRun,
            IReadOnlyList<Route> changedRoutes,
            IReadOnlyList<Guid> removedRouteIds,
            IReadOnlyList<RoutePlanningUnassigned> unassigned,
            CancellationToken cancellationToken)
        {
            newRun.Complete(unassigned);
            SavedRoutes = routes
                .Where(route => !removedRouteIds.Contains(route.Id)
                    && changedRoutes.All(changed => changed.Id != route.Id))
                .Concat(changedRoutes)
                .ToArray();
            Suggestion = new(newRun.Id, newRun.PickupDate, newRun.CreatedAt, [], []);
            return Task.CompletedTask;
        }

        public Task<CoordinatorRouteSuggestion?> GetSuggestionAsync(
            Guid planningRunId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Suggestion);

        public Task<RouteSuggestionData> GetSuggestionDataAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveSuggestionAsync(
            DateOnly pickupDate,
            IReadOnlyList<Route> savedRoutes,
            RoutePlanningRun newRun,
            IReadOnlyList<RoutePlanningUnassigned> unassigned,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task FailPlanningRunAsync(
            RoutePlanningRun failedRun,
            CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<CoordinatorRouteSuggestion?> GetLatestSuggestionAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) => Task.FromResult(Suggestion);
    }

    private sealed class RecordingPlanner(
        Func<RoutePlanInput, RoutePlanResult> plan) : IRoutePlanner
    {
        public int CallCount { get; private set; }
        public RoutePlanInput? Input { get; private set; }

        public Task<RoutePlanResult> PlanAsync(
            RoutePlanInput input,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Input = input;
            return Task.FromResult(plan(input));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
