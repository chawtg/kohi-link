using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;

namespace KohiLink.Application.UnitTests.Routing;

public sealed class SuggestRoutesHandlerTests
{
    private static readonly DateOnly PickupDate = new(2026, 12, 15);
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SuggestRoutes_TwelvePickupsAndTwoDrivers_SavesDraftRoutesAndKeepsPickupsScheduled()
    {
        var bookings = Enumerable.Range(1, 12)
            .Select(number => CreateScheduledBooking(number))
            .ToArray();
        var drivers = new[] { CreateDriver("driver-1"), CreateDriver("driver-2") };
        var store = new RecordingRouteSuggestionStore(bookings, drivers);
        var planner = new RecordingRoutePlanner(input => CreatePlan(input));
        var result = await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        Assert.Equal(SuggestRoutesStatus.Suggested, result.Status);
        Assert.Equal(12, planner.Input!.Pickups.Count);
        Assert.Equal(2, planner.Input.Vehicles.Count);
        Assert.Equal(2, store.SavedRoutes.Count);
        Assert.All(store.SavedRoutes, route => Assert.Equal(RouteStatus.Draft, route.Status));
        Assert.All(bookings, booking => Assert.Equal(BookingStatus.Scheduled, booking.Status));
        Assert.Equal(
            bookings.Select(booking => booking.Id).Order().ToArray(),
            store.SavedRoutes.SelectMany(route => route.Stops)
                .Select(stop => stop.BookingId)
                .Order()
                .ToArray());
    }

    [Fact]
    public async Task SuggestRoutes_OverCapacityPickup_IsListedWithReason()
    {
        var booking = CreateScheduledBooking(
            1,
            Enumerable.Repeat(
                new BookingItem("Small", 30m, 20, 20, 20),
                20));
        var store = new RecordingRouteSuggestionStore(
            [booking],
            [CreateDriver("driver-1", maxLoadKg: 500m)]);
        var planner = new RecordingRoutePlanner(input =>
            new RoutePlanResult([], [input.Pickups[0].Id]));

        var result = await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        Assert.Equal(SuggestRoutesStatus.Suggested, result.Status);
        var unassigned = Assert.Single(store.SavedRun!.Unassigned);
        Assert.Equal(booking.Id, unassigned.BookingId);
        Assert.Equal("Over capacity", unassigned.Reason);
        Assert.Empty(store.SavedRoutes);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_UnassignedPickupThatFits_ReturnsCouldNotFitReasonAndStaysScheduled()
    {
        var booking = CreateScheduledBooking(1);
        var store = new RecordingRouteSuggestionStore([booking], [CreateDriver("driver-1")]);
        var planner = new RecordingRoutePlanner(input =>
            new RoutePlanResult([], [input.Pickups[0].Id]));

        var result = await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        Assert.Equal(SuggestRoutesStatus.Suggested, result.Status);
        var unassigned = Assert.Single(store.SavedRun!.Unassigned);
        Assert.Equal(booking.Id, unassigned.BookingId);
        Assert.Equal("Could not fit with the other pickups", unassigned.Reason);
        Assert.Empty(store.SavedRoutes);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_MorningPickupAndAfternoonShift_ReturnsOutsideShiftReason()
    {
        var booking = CreateScheduledBooking(1);
        var driver = CreateDriver(
            "driver-1",
            shiftStart: new TimeOnly(13, 0),
            shiftEnd: new TimeOnly(17, 0));
        var store = new RecordingRouteSuggestionStore([booking], [driver]);
        var planner = new RecordingRoutePlanner(input =>
            new RoutePlanResult([], [input.Pickups[0].Id]));

        await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        var pickupInput = Assert.Single(planner.Input!.Pickups);
        Assert.Equal(32_400, pickupInput.WindowStartSeconds);
        Assert.Equal(46_800, pickupInput.WindowEndSeconds);
        var vehicleInput = Assert.Single(planner.Input.Vehicles);
        Assert.Equal(46_800, vehicleInput.ShiftStartSeconds);
        Assert.Equal(61_200, vehicleInput.ShiftEndSeconds);
        var unassigned = Assert.Single(store.SavedRun!.Unassigned);
        Assert.Equal("Outside shift", unassigned.Reason);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_PickupAtSlotEnd_IsAccepted()
    {
        var booking = CreateScheduledBooking(1);
        var store = new RecordingRouteSuggestionStore([booking], [CreateDriver("driver-1")]);
        var planner = new RecordingRoutePlanner(input => new RoutePlanResult(
            [
                new RoutePlanRoute(
                    input.Vehicles[0].Id,
                    32_400,
                    14_400,
                    0,
                    [new RoutePlanStop(input.Pickups[0].Id, 46_800, 0)])
            ],
            []));

        await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        var stop = Assert.Single(Assert.Single(store.SavedRoutes).Stops);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero),
            stop.PlannedArrivalAt);
    }

    [Fact]
    public async Task SuggestRoutes_PickupAfterSlotEnd_RejectsWithoutSaving()
    {
        var booking = CreateScheduledBooking(1);
        var store = new RecordingRouteSuggestionStore([booking], [CreateDriver("driver-1")]);
        var planner = new RecordingRoutePlanner(input => new RoutePlanResult(
            [
                new RoutePlanRoute(
                    input.Vehicles[0].Id,
                    32_400,
                    14_460,
                    0,
                    [new RoutePlanStop(input.Pickups[0].Id, 46_860, 0)])
            ],
            []));

        var exception = await Assert.ThrowsAsync<InvalidRoutePlanException>(() =>
            CreateHandler(store, planner).HandleAsync(
                new SuggestRoutesCommand(PickupDate, null),
                CancellationToken.None));

        Assert.Contains("outside its time window", exception.Message);
        Assert.Empty(store.SavedRoutes);
        Assert.Null(store.SavedRun);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_StopInsideSlotButOutsideDriverShift_RejectsWithoutSaving()
    {
        var booking = CreateScheduledBooking(1, slot: "Afternoon");
        var store = new RecordingRouteSuggestionStore(
            [booking],
            [
                CreateDriver(
                    "driver-1",
                    shiftStart: new TimeOnly(9, 0),
                    shiftEnd: new TimeOnly(15, 0))
            ]);
        var planner = new RecordingRoutePlanner(input => new RoutePlanResult(
            [
                new RoutePlanRoute(
                    input.Vehicles[0].Id,
                    32_400,
                    22_260,
                    0,
                    [new RoutePlanStop(input.Pickups[0].Id, 54_060, 0)])
            ],
            []));

        var exception = await Assert.ThrowsAsync<InvalidRoutePlanException>(() =>
            CreateHandler(store, planner).HandleAsync(
                new SuggestRoutesCommand(PickupDate, null),
                CancellationToken.None));

        Assert.Contains("outside its time window", exception.Message);
        Assert.Empty(store.SavedRoutes);
        Assert.Null(store.SavedRun);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_MoreThanThreeDrivers_RequiresSelectionBeforeCallingPlanner()
    {
        var store = new RecordingRouteSuggestionStore(
            [CreateScheduledBooking(1)],
            Enumerable.Range(1, 4).Select(id => CreateDriver($"driver-{id}")).ToArray());
        var planner = new RecordingRoutePlanner(_ => throw new InvalidOperationException());

        var result = await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        Assert.Equal(SuggestRoutesStatus.DriverSelectionRequired, result.Status);
        Assert.Equal(0, planner.CallCount);
        Assert.Empty(store.SavedRoutes);
    }

    [Fact]
    public async Task SuggestRoutes_ServiceReturnsOverCapacityRoute_RejectsWithoutSaving()
    {
        var booking = CreateScheduledBooking(1);
        var store = new RecordingRouteSuggestionStore(
            [booking],
            [CreateDriver("driver-1", maxLoadKg: 1m)]);
        var planner = new RecordingRoutePlanner(input => new RoutePlanResult(
            [
                new RoutePlanRoute(
                    input.Vehicles[0].Id,
                    32_400,
                    3_600,
                    0,
                    [new RoutePlanStop(input.Pickups[0].Id, 36_000, 0)])
            ],
            []));

        await Assert.ThrowsAsync<InvalidRoutePlanException>(() =>
            CreateHandler(store, planner).HandleAsync(
                new SuggestRoutesCommand(PickupDate, null),
                CancellationToken.None));

        Assert.Empty(store.SavedRoutes);
        Assert.Null(store.SavedRun);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_NoAvailableDrivers_ReturnsWithoutCallingPlanner()
    {
        var store = new RecordingRouteSuggestionStore(
            [CreateScheduledBooking(1)],
            []);
        var planner = new RecordingRoutePlanner(_ => throw new InvalidOperationException());

        var result = await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        Assert.Equal(SuggestRoutesStatus.NoAvailableDrivers, result.Status);
        Assert.Equal(0, planner.CallCount);
        Assert.Empty(store.SavedRoutes);
    }

    [Fact]
    public async Task SuggestRoutes_DailyQuotaIsReached_DoesNotCallPlanner()
    {
        var store = new RecordingRouteSuggestionStore(
            [CreateScheduledBooking(1)],
            [CreateDriver("driver-1")])
        {
            CanStartRun = false
        };
        var planner = new RecordingRoutePlanner(_ => throw new InvalidOperationException());

        await Assert.ThrowsAsync<RoutePlanningUnavailableException>(() =>
            CreateHandler(store, planner).HandleAsync(
                new SuggestRoutesCommand(PickupDate, null),
                CancellationToken.None));

        Assert.Equal(0, planner.CallCount);
        Assert.Empty(store.SavedRoutes);
    }

    [Fact]
    public async Task SuggestRoutes_PlannedTimes_AreMappedToUtcWithWaitingTime()
    {
        var booking = CreateScheduledBooking(1);
        var store = new RecordingRouteSuggestionStore([booking], [CreateDriver("driver-1")]);
        var planner = new RecordingRoutePlanner(input => new RoutePlanResult(
            [
                new RoutePlanRoute(
                    input.Vehicles[0].Id,
                    32_400,
                    3_600,
                    3_700,
                    [new RoutePlanStop(input.Pickups[0].Id, 36_000, 3_700)])
            ],
            []));

        await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        var route = Assert.Single(store.SavedRoutes);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 20, 0, 0, TimeSpan.Zero),
            route.PlannedDepartureAt);
        var stop = Assert.Single(route.Stops);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 22, 1, 40, TimeSpan.Zero),
            stop.PlannedArrivalAt);
        var localArrival = TimeZoneInfo.ConvertTime(
            stop.PlannedArrivalAt!.Value,
            TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland"));
        Assert.InRange(
            TimeOnly.FromDateTime(localArrival.DateTime),
            new TimeOnly(9, 0),
            new TimeOnly(13, 0));
        Assert.Equal(3_700, stop.WaitingTimeSeconds);
    }

    [Fact]
    public async Task SuggestRoutes_FractionalGramPickupWeight_IsRoundedUpForCapacityChecks()
    {
        var booking = CreateScheduledBooking(
            1,
            [new BookingItem("Small", 0.1001m, 20, 20, 20)]);
        var store = new RecordingRouteSuggestionStore([booking], [CreateDriver("driver-1")]);
        var planner = new RecordingRoutePlanner(input => CreatePlan(input));

        await CreateHandler(store, planner).HandleAsync(
            new SuggestRoutesCommand(PickupDate, null),
            CancellationToken.None);

        Assert.Equal(101, Assert.Single(planner.Input!.Pickups).WeightGrams);
    }

    private static SuggestRoutesHandler CreateHandler(
        RecordingRouteSuggestionStore store,
        RecordingRoutePlanner planner) =>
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

    private static Booking CreateScheduledBooking(
        int number,
        IEnumerable<BookingItem>? items = null,
        string slot = "Morning")
    {
        var booking = new Booking(
            $"KL-PLAN{number:000000}",
            "customer-id",
            "1 Queen Street",
            null,
            "Auckland Central",
            -36.8485,
            174.7633,
            PickupDate,
            slot,
            "0210000000",
            Now,
            items ?? [new BookingItem("Small", 2m, 20, 20, 20)]);
        booking.ChangeStatus(BookingStatus.Scheduled);
        return booking;
    }

    private static RoutePlanningDriver CreateDriver(
        string id,
        decimal maxLoadKg = 100m,
        TimeOnly? shiftStart = null,
        TimeOnly? shiftEnd = null) =>
        new(
            id,
            id,
            Guid.NewGuid(),
            "ABC123",
            maxLoadKg,
            1m,
            shiftStart ?? new TimeOnly(9, 0),
            shiftEnd ?? new TimeOnly(17, 0));

    private static RoutePlanResult CreatePlan(RoutePlanInput input)
    {
        var routes = input.Vehicles.Select(vehicle =>
        {
            var pickups = input.Pickups
                .Where((_, index) => index % input.Vehicles.Count == vehicle.Id - 1)
                .Select(pickup => new RoutePlanStop(pickup.Id, 36_000, 0))
                .ToArray();
            return new RoutePlanRoute(vehicle.Id, 32_400, 3_600, 0, pickups);
        }).Where(route => route.Stops.Count > 0).ToArray();
        return new(routes, []);
    }

    private sealed class RecordingRouteSuggestionStore(
        IReadOnlyList<Booking> pickups,
        IReadOnlyList<RoutePlanningDriver> drivers) : IRouteSuggestionStore
    {
        public IReadOnlyList<Route> SavedRoutes { get; private set; } = [];
        public RoutePlanningRun? SavedRun { get; private set; }
        public RoutePlanningRun? FailedRun { get; private set; }
        public bool CanStartRun { get; init; } = true;

        public Task<bool> TryStartPlanningRunAsync(
            RoutePlanningRun planningRun,
            int dailyRequestLimit,
            CancellationToken cancellationToken) =>
            Task.FromResult(CanStartRun);

        public Task<RouteSuggestionData> GetSuggestionDataAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult(new RouteSuggestionData(pickups, drivers));

        public Task SaveSuggestionAsync(
            DateOnly pickupDate,
            IReadOnlyList<Route> routes,
            RoutePlanningRun planningRun,
            IReadOnlyList<RoutePlanningUnassigned> unassigned,
            CancellationToken cancellationToken)
        {
            planningRun.Complete(unassigned);
            SavedRoutes = routes;
            SavedRun = planningRun;
            return Task.CompletedTask;
        }

        public Task<RouteSuggestionEditData?> GetSuggestionForEditAsync(
            Guid planningRunId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RouteSuggestionEditData?>(null);

        public Task SaveEditedSuggestionAsync(
            Guid previousPlanningRunId,
            RoutePlanningRun planningRun,
            IReadOnlyList<Route> changedRoutes,
            IReadOnlyList<Guid> removedRouteIds,
            IReadOnlyList<RoutePlanningUnassigned> unassigned,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task FailPlanningRunAsync(
            RoutePlanningRun planningRun,
            CancellationToken cancellationToken)
        {
            FailedRun = planningRun;
            return Task.CompletedTask;
        }

        public Task<CoordinatorRouteSuggestion?> GetSuggestionAsync(
            Guid planningRunId,
            CancellationToken cancellationToken) =>
            GetLatestSuggestionAsync(PickupDate, cancellationToken);

        public Task<CoordinatorRouteSuggestion?> GetLatestSuggestionAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult<CoordinatorRouteSuggestion?>(
                SavedRun is null
                    ? null
                    : new CoordinatorRouteSuggestion(
                        SavedRun.Id,
                        SavedRun.PickupDate,
                        SavedRun.CreatedAt,
                        [],
                        []));
    }

    private sealed class RecordingRoutePlanner(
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

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
