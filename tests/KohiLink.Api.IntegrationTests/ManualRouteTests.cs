using System.Net;
using System.Net.Http.Json;
using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Fleet;
using KohiLink.Domain.Routing;
using KohiLink.Infrastructure.Identity;

namespace KohiLink.Api.IntegrationTests;

public sealed class ManualRouteTests :
    IClassFixture<CustomerBookingTests.CustomerBookingApplicationFactory>
{
    private static readonly DateOnly PickupDate = new(2026, 12, 15);
    private readonly CustomerBookingTests.CustomerBookingApplicationFactory _factory;

    public ManualRouteTests(CustomerBookingTests.CustomerBookingApplicationFactory factory)
    {
        _factory = factory;
        _factory.RouteStore.Reset();
        _factory.SuggestionStore.Reset();
        _factory.RoutePlanner.Reset();
        _factory.Notifications.Reset();
    }

    [Fact]
    public async Task AssignAndReorderRoute_DriverReadsSavedStopOrder()
    {
        var bookings = new[]
        {
            CreateBooking("KL-MANUAL01"),
            CreateBooking("KL-MANUAL02"),
            CreateBooking("KL-MANUAL03")
        };
        _factory.RouteStore.Reset(bookings);
        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);

        var assignment = await coordinatorClient.PostAsJsonAsync(
            "/api/coordinator/routes",
            new
            {
                driverId = "customer-test-id",
                pickupDate = PickupDate,
                bookingIds = new[] { bookings[2].Id, bookings[0].Id, bookings[1].Id }
            });
        var assignedRoute = await assignment.Content.ReadFromJsonAsync<AssignedRouteResponse>();

        Assert.Equal(HttpStatusCode.OK, assignment.StatusCode);
        Assert.NotNull(assignedRoute?.RouteId);
        Assert.All(bookings, booking => Assert.Equal(BookingStatus.Assigned, booking.Status));
        Assert.Equal(3, _factory.RouteStore.History.Count);
        Assert.Equal(
            [BookingStatus.Assigned, BookingStatus.Assigned, BookingStatus.Assigned],
            _factory.Notifications.NotifiedStatuses);

        using var driverClient = _factory.CreateClient();
        await SignInAsAsync(driverClient, IdentityRoles.Driver);
        var routeResponse = await driverClient.GetAsync(
            $"/api/driver/route?date={PickupDate:yyyy-MM-dd}");
        var route = await routeResponse.Content.ReadFromJsonAsync<ManualRouteView>();

        Assert.Equal(HttpStatusCode.OK, routeResponse.StatusCode);
        Assert.Collection(
            route!.Stops,
            stop => Assert.Equal(bookings[2].Id, stop.BookingId),
            stop => Assert.Equal(bookings[0].Id, stop.BookingId),
            stop => Assert.Equal(bookings[1].Id, stop.BookingId));
        Assert.Equal(-36.8485, route.Stops[0].Latitude);
        Assert.Equal(174.7633, route.Stops[0].Longitude);

        var reorderedIds = new[] { bookings[1].Id, bookings[2].Id, bookings[0].Id };
        var reorderResponse = await coordinatorClient.PutAsJsonAsync(
            $"/api/coordinator/routes/{assignedRoute!.RouteId}/stops",
            new { bookingIds = reorderedIds });
        var updatedRouteResponse = await driverClient.GetAsync(
            $"/api/driver/route?date={PickupDate:yyyy-MM-dd}");
        var updatedRoute = await updatedRouteResponse.Content.ReadFromJsonAsync<ManualRouteView>();

        Assert.Equal(HttpStatusCode.NoContent, reorderResponse.StatusCode);
        Assert.Equal(
            reorderedIds,
            updatedRoute!.Stops.Select(stop => stop.BookingId));
    }

    [Fact]
    public async Task Driver_DoesNotSeeDraftRouteUntilCoordinatorApprovesIt()
    {
        var booking = CreateBooking("KL-APPROVE01");
        _factory.RouteStore.Reset(booking);
        var route = _factory.RouteStore.SeedDraftRoute(booking);

        using var driverClient = _factory.CreateClient();
        await SignInAsAsync(driverClient, IdentityRoles.Driver);
        var draftResponse = await driverClient.GetAsync(
            $"/api/driver/route?date={PickupDate:yyyy-MM-dd}");

        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        var approvalResponse = await coordinatorClient.PostAsync(
            $"/api/coordinator/routes/{route.Id}/approve",
            null);
        var approvedResponse = await driverClient.GetAsync(
            $"/api/driver/route?date={PickupDate:yyyy-MM-dd}");
        var approvedRoute = await approvedResponse.Content.ReadFromJsonAsync<ManualRouteView>();

        Assert.Equal(HttpStatusCode.NotFound, draftResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approvalResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, approvedResponse.StatusCode);
        Assert.Equal(RouteStatus.Approved, route.Status);
        Assert.Equal(BookingStatus.Assigned, booking.Status);
        Assert.Single(_factory.RouteStore.History);
        Assert.Equal("Assigned", approvedRoute!.Stops.Single().Status);
        Assert.Equal([BookingStatus.Assigned], _factory.Notifications.NotifiedStatuses);
    }

    [Fact]
    public async Task Approve_OverCapacityRoute_ReturnsExcessAndLeavesPickupsScheduled()
    {
        var booking = CreateBooking("KL-APPROVE02", weightKg: 7m);
        _factory.RouteStore.Reset([booking], maxLoadKg: 5m, cargoVolumeM3: 0.0001m);
        var route = _factory.RouteStore.SeedDraftRoute(booking);
        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);

        var response = await coordinatorClient.PostAsync(
            $"/api/coordinator/routes/{route.Id}/approve",
            null);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("2 kg", problem!.Errors["routeId"][0]);
        Assert.Contains("0.0059 m³", problem.Errors["routeId"][0]);
        Assert.Equal(RouteStatus.Draft, route.Status);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
        Assert.Empty(_factory.RouteStore.History);
    }

    [Fact]
    public async Task Driver_StartArriveAndCollectStop_RecordsProgressForRouteView()
    {
        var booking = CreateBooking("KL-MANUAL11");
        _factory.RouteStore.Reset(booking);
        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        var assignment = await coordinatorClient.PostAsJsonAsync(
            "/api/coordinator/routes",
            new
            {
                driverId = "customer-test-id",
                pickupDate = PickupDate,
                bookingIds = new[] { booking.Id }
            });
        Assert.Equal(HttpStatusCode.OK, assignment.StatusCode);

        using var driverClient = _factory.CreateClient();
        await SignInAsAsync(driverClient, IdentityRoles.Driver);
        var actionUrl = $"/api/driver/route/stops/{booking.Id}";

        var collectBeforeStart = await driverClient.PostAsync(
            $"{actionUrl}/collect?date={PickupDate:yyyy-MM-dd}",
            null);
        Assert.Equal(HttpStatusCode.Conflict, collectBeforeStart.StatusCode);
        Assert.Equal(BookingStatus.Assigned, booking.Status);

        var startResponse = await driverClient.PostAsync(
            $"{actionUrl}/start?date={PickupDate:yyyy-MM-dd}",
            null);
        Assert.Equal(HttpStatusCode.NoContent, startResponse.StatusCode);
        Assert.Equal(BookingStatus.EnRoute, booking.Status);

        var retryStart = await driverClient.PostAsync(
            $"{actionUrl}/start?date={PickupDate:yyyy-MM-dd}",
            null);
        Assert.Equal(HttpStatusCode.NoContent, retryStart.StatusCode);
        Assert.Equal(2, _factory.RouteStore.History.Count);

        var arriveResponse = await driverClient.PostAsync(
            $"{actionUrl}/arrive?date={PickupDate:yyyy-MM-dd}",
            null);
        Assert.Equal(HttpStatusCode.NoContent, arriveResponse.StatusCode);
        Assert.Equal(BookingStatus.EnRoute, booking.Status);

        var collectResponse = await driverClient.PostAsync(
            $"{actionUrl}/collect?date={PickupDate:yyyy-MM-dd}",
            null);
        var routeResponse = await driverClient.GetAsync(
            $"/api/driver/route?date={PickupDate:yyyy-MM-dd}");
        var route = await routeResponse.Content.ReadFromJsonAsync<ManualRouteView>();

        Assert.Equal(HttpStatusCode.NoContent, collectResponse.StatusCode);
        Assert.Equal(BookingStatus.Collected, booking.Status);
        Assert.Equal(3, _factory.RouteStore.History.Count);
        Assert.Equal(
            [BookingStatus.Assigned, BookingStatus.Collected],
            _factory.Notifications.NotifiedStatuses);

        var changeCollectedStop = await driverClient.PostAsync(
            $"{actionUrl}/start?date={PickupDate:yyyy-MM-dd}",
            null);
        Assert.NotNull(route!.Stops.Single().ArrivedAt);
        Assert.Equal("Collected", route.Stops.Single().Status);
        Assert.Equal(HttpStatusCode.Conflict, changeCollectedStop.StatusCode);
        Assert.Equal(BookingStatus.Collected, booking.Status);

        var retryCollect = await driverClient.PostAsync(
            $"{actionUrl}/collect?date={PickupDate:yyyy-MM-dd}",
            null);
        Assert.Equal(HttpStatusCode.NoContent, retryCollect.StatusCode);
        Assert.Equal(3, _factory.RouteStore.History.Count);
    }

    [Fact]
    public async Task Driver_FailStop_SavesReasonAndShowsItToCoordinator()
    {
        var booking = CreateBooking("KL-MANUAL12");
        _factory.RouteStore.Reset(booking);
        _factory.Store.ResetCoordinatorBookings(booking);
        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        await AssignRouteAsync(coordinatorClient, booking);

        using var driverClient = _factory.CreateClient();
        await SignInAsAsync(driverClient, IdentityRoles.Driver);
        var actionUrl = $"/api/driver/route/stops/{booking.Id}";
        var startResponse = await driverClient.PostAsync(
            $"{actionUrl}/start?date={PickupDate:yyyy-MM-dd}",
            null);
        var failResponse = await driverClient.PostAsJsonAsync(
            $"{actionUrl}/failed?date={PickupDate:yyyy-MM-dd}",
            new { reason = "CustomerNotAvailable", note = (string?)null });
        var routeResponse = await driverClient.GetAsync(
            $"/api/driver/route?date={PickupDate:yyyy-MM-dd}");
        var route = await routeResponse.Content.ReadFromJsonAsync<ManualRouteView>();
        var listResponse = await coordinatorClient.GetAsync(
            $"/api/coordinator/bookings?status=Failed&pickupDate={PickupDate:yyyy-MM-dd}");
        var bookings = await listResponse.Content.ReadFromJsonAsync<CoordinatorBookingListItem[]>();
        var detailsResponse = await coordinatorClient.GetAsync(
            $"/api/coordinator/bookings/{booking.Id}");
        var details = await detailsResponse.Content.ReadFromJsonAsync<CoordinatorBookingDetails>();

        Assert.Equal(HttpStatusCode.NoContent, startResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, failResponse.StatusCode);
        Assert.Equal(BookingStatus.Failed, booking.Status);
        Assert.Equal("Customer not available", route!.Stops.Single().FailureReason);
        Assert.Null(route.Stops.Single().FailureNote);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Equal("Customer not available", Assert.Single(bookings!).FailureReason);
        Assert.Equal(HttpStatusCode.OK, detailsResponse.StatusCode);
        Assert.Equal("Customer not available", details!.FailureReason);
        Assert.Null(details.FailureNote);
        Assert.Equal(
            [BookingStatus.Assigned, BookingStatus.Failed],
            _factory.Notifications.NotifiedStatuses);
    }

    [Fact]
    public async Task Driver_FailStop_WithoutReasonIsRejected()
    {
        var booking = CreateBooking("KL-MANUAL13");
        _factory.RouteStore.Reset(booking);
        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        await AssignRouteAsync(coordinatorClient, booking);

        using var driverClient = _factory.CreateClient();
        await SignInAsAsync(driverClient, IdentityRoles.Driver);
        var actionUrl = $"/api/driver/route/stops/{booking.Id}";
        await driverClient.PostAsync(
            $"{actionUrl}/start?date={PickupDate:yyyy-MM-dd}",
            null);
        var response = await driverClient.PostAsJsonAsync(
            $"{actionUrl}/failed?date={PickupDate:yyyy-MM-dd}",
            new { reason = "", note = (string?)null });
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Select a reason", problem!.Errors["reason"][0]);
        Assert.Equal(BookingStatus.EnRoute, booking.Status);
    }

    [Fact]
    public async Task Driver_FailStop_OtherRequiresNoteBetweenOneAndTwoHundredCharacters()
    {
        var bookings = Enumerable.Range(14, 4)
            .Select(number => CreateBooking($"KL-MANUAL{number}"))
            .ToArray();
        _factory.RouteStore.Reset(bookings);
        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        await AssignRouteAsync(coordinatorClient, bookings);

        using var driverClient = _factory.CreateClient();
        await SignInAsAsync(driverClient, IdentityRoles.Driver);
        foreach (var booking in bookings)
        {
            var actionUrl = $"/api/driver/route/stops/{booking.Id}";
            var startResponse = await driverClient.PostAsync(
                $"{actionUrl}/start?date={PickupDate:yyyy-MM-dd}",
                null);
            Assert.Equal(HttpStatusCode.NoContent, startResponse.StatusCode);
        }

        var emptyNoteResponse = await FailWithOtherAsync(driverClient, bookings[0], string.Empty);
        var oversizedNoteResponse = await FailWithOtherAsync(
            driverClient,
            bookings[1],
            new string('x', 201));
        var oneCharacterResponse = await FailWithOtherAsync(driverClient, bookings[2], "x");
        var twoHundredCharacters = new string('x', 200);
        var twoHundredCharactersResponse = await FailWithOtherAsync(
            driverClient,
            bookings[3],
            twoHundredCharacters);

        Assert.Equal(HttpStatusCode.BadRequest, emptyNoteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, oversizedNoteResponse.StatusCode);
        Assert.Equal(BookingStatus.EnRoute, bookings[0].Status);
        Assert.Equal(BookingStatus.EnRoute, bookings[1].Status);
        Assert.Equal(HttpStatusCode.NoContent, oneCharacterResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, twoHundredCharactersResponse.StatusCode);
        Assert.Equal(BookingStatus.Failed, bookings[2].Status);
        Assert.Equal("x", bookings[2].FailureNote);
        Assert.Equal(BookingStatus.Failed, bookings[3].Status);
        Assert.Equal(twoHundredCharacters, bookings[3].FailureNote);
    }

    [Fact]
    public async Task ListAssignmentPickups_OnlyScheduledBookingsAreOffered()
    {
        var scheduled = CreateBooking("KL-MANUAL04");
        var assigned = CreateBooking("KL-MANUAL05", BookingStatus.Assigned);
        var cancelled = CreateBooking("KL-MANUAL06", BookingStatus.Cancelled);
        _factory.RouteStore.Reset(scheduled, assigned, cancelled);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.GetAsync(
            $"/api/coordinator/routes/pickups?date={PickupDate:yyyy-MM-dd}");
        var pickups = await response.Content.ReadFromJsonAsync<ManualPickupOption[]>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new[] { scheduled.Id }, pickups?.Select(pickup => pickup.Id));
    }

    [Fact]
    public async Task Assign_ExceedsVehicleCapacity_ReturnsWeightAndVolumeOverage()
    {
        var bookings = new[]
        {
            CreateBooking("KL-MANUAL07", weightKg: 6m),
            CreateBooking("KL-MANUAL08", weightKg: 6m),
            CreateBooking("KL-MANUAL09", weightKg: 6m)
        };
        _factory.RouteStore.Reset(bookings, maxLoadKg: 10m, cargoVolumeM3: 0.01m);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes",
            new
            {
                driverId = "customer-test-id",
                pickupDate = PickupDate,
                bookingIds = bookings.Select(booking => booking.Id).ToArray()
            });
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            "Vehicle capacity exceeded by 8 kg and 0.008 m³.",
            problem!.Errors["bookingIds"][0]);
        Assert.Null(_factory.RouteStore.SavedRoute);
        Assert.All(bookings, booking => Assert.Equal(BookingStatus.Scheduled, booking.Status));
    }

    [Fact]
    public async Task Assign_DriverWithoutShiftForDate_IsRejected()
    {
        var booking = CreateBooking("KL-MANUAL10");
        _factory.RouteStore.Reset(booking);
        _factory.RouteStore.Shift = null;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes",
            new
            {
                driverId = "customer-test-id",
                pickupDate = PickupDate,
                bookingIds = new[] { booking.Id }
            });
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains(
            "not working on the pickup date",
            problem!.Errors["driverId"][0]);
        Assert.Null(_factory.RouteStore.SavedRoute);
    }

    [Fact]
    public async Task SuggestRoutes_NoAvailableDrivers_ReturnsConflictWithoutCallingPlanner()
    {
        _factory.SuggestionStore.Reset([CreateBooking("KL-SUGGEST01")], []);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes/suggest",
            new { pickupDate = PickupDate });
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("No available drivers", problem!.Title);
        Assert.Equal(0, _factory.RoutePlanner.CallCount);
        Assert.Empty(_factory.SuggestionStore.SavedRoutes);
    }

    [Fact]
    public async Task SuggestRoutes_MoreThanThreeDriversRequiresSelectionThenReturnsDraftSuggestion()
    {
        _factory.SuggestionStore.Reset(
            [CreateBooking("KL-SUGGEST02")],
            CreatePlanningDrivers(4));
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var missingSelection = await client.PostAsJsonAsync(
            "/api/coordinator/routes/suggest",
            new { pickupDate = PickupDate });
        var validation = await missingSelection.Content
            .ReadFromJsonAsync<ValidationProblemResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, missingSelection.StatusCode);
        Assert.Contains("Choose up to 3", validation!.Errors["driverIds"][0]);
        Assert.Equal(0, _factory.RoutePlanner.CallCount);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes/suggest",
            new { pickupDate = PickupDate, driverIds = new[] { "driver-1", "driver-2" } });
        var suggestion = await response.Content.ReadFromJsonAsync<CoordinatorRouteSuggestion>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(suggestion);
        Assert.Equal(1, _factory.RoutePlanner.CallCount);
        Assert.Single(_factory.SuggestionStore.SavedRun!.Unassigned);
        var savedPickups = await _factory.SuggestionStore.GetSuggestionDataAsync(
            PickupDate,
            CancellationToken.None);
        Assert.Equal(BookingStatus.Scheduled, Assert.Single(savedPickups.Pickups).Status);
    }

    [Fact]
    public async Task SuggestRoutes_ServiceUnavailable_ReturnsManualPlanningMessageAndCreatesNoRoutes()
    {
        _factory.SuggestionStore.Reset(
            [CreateBooking("KL-SUGGEST03")],
            CreatePlanningDrivers(1));
        _factory.RoutePlanner.Failure = new RoutePlanningUnavailableException(
            "Route suggestion is unavailable. You can still assign pickups manually.");
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes/suggest",
            new { pickupDate = PickupDate });
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("assign pickups manually", problem!.Detail);
        Assert.Empty(_factory.SuggestionStore.SavedRoutes);
        Assert.Null(_factory.SuggestionStore.SavedRun);
    }

    [Fact]
    public async Task SuggestRoutes_InvalidPlan_ReturnsClearErrorAndKeepsManualAssignmentAvailable()
    {
        var booking = CreateBooking("KL-SUGGEST05");
        _factory.SuggestionStore.Reset([booking], CreatePlanningDrivers(1));
        _factory.RoutePlanner.Plan = input => new RoutePlanResult(
            [
                new RoutePlanRoute(
                    input.Vehicles[0].Id,
                    32_400,
                    14_460,
                    0,
                    [new RoutePlanStop(input.Pickups[0].Id, 46_860, 0)])
            ],
            []);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes/suggest",
            new { pickupDate = PickupDate });
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("Route suggestion could not be verified", problem!.Title);
        Assert.Contains("outside its time window", problem.Detail);
        Assert.Contains("assign pickups manually", problem.Detail);
        Assert.Empty(_factory.SuggestionStore.SavedRoutes);
        Assert.Null(_factory.SuggestionStore.SavedRun);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
    }

    [Fact]
    public async Task SuggestRoutes_DailyQuotaReached_ReturnsUnavailableWithoutCallingPlanner()
    {
        _factory.SuggestionStore.Reset(
            [CreateBooking("KL-SUGGEST04")],
            CreatePlanningDrivers(1));
        _factory.SuggestionStore.CanStartRun = false;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/routes/suggest",
            new { pickupDate = PickupDate });
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("daily quota", problem!.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, _factory.RoutePlanner.CallCount);
        Assert.Empty(_factory.SuggestionStore.SavedRoutes);
    }

    private static Booking CreateBooking(
        string reference,
        BookingStatus status = BookingStatus.Scheduled,
        decimal weightKg = 1m)
    {
        var booking = new Booking(
            reference,
            "customer-test-id",
            "12 Queen Street, Auckland",
            "Call on arrival",
            "Auckland Central",
            -36.8485,
            174.7633,
            PickupDate,
            "Morning",
            "+64210000000",
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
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

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task AssignRouteAsync(HttpClient coordinatorClient, params Booking[] bookings)
    {
        var response = await coordinatorClient.PostAsJsonAsync(
            "/api/coordinator/routes",
            new
            {
                driverId = "customer-test-id",
                pickupDate = PickupDate,
                bookingIds = bookings.Select(booking => booking.Id).ToArray()
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task<HttpResponseMessage> FailWithOtherAsync(
        HttpClient driverClient,
        Booking booking,
        string note) =>
        driverClient.PostAsJsonAsync(
            $"/api/driver/route/stops/{booking.Id}/failed?date={PickupDate:yyyy-MM-dd}",
            new { reason = "Other", note });

    private static IReadOnlyList<RoutePlanningDriver> CreatePlanningDrivers(int count) =>
        Enumerable.Range(1, count)
            .Select(number => new RoutePlanningDriver(
                $"driver-{number}",
                $"Driver {number}",
                Guid.NewGuid(),
                $"VAN{number}",
                100m,
                1m,
                new TimeOnly(9, 0),
                new TimeOnly(17, 0)))
            .ToArray();

    private sealed record AssignedRouteResponse(Guid RouteId, string Status);

    private sealed record ValidationProblemResponse(Dictionary<string, string[]> Errors);

    private sealed record ProblemDetailsResponse(string? Title, string? Detail);
}

public sealed class RecordingManualRouteStore : IManualRouteStore
{
    private readonly List<Booking> _bookings = [];
    private Vehicle _vehicle = new("MANUAL", 100m, 1m);

    public DriverShift? Shift { get; set; }
    public Route? SavedRoute { get; private set; }
    public List<BookingStatusHistory> History { get; } = [];

    public Route SeedDraftRoute(params Booking[] bookings)
    {
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var route = Route.CreateDraft(
            "customer-test-id",
            new DateOnly(2026, 12, 15),
            _vehicle.Id,
            now,
            now.AddHours(9),
            3_600,
            0,
            bookings.Select((booking, index) => new PlannedRouteStop(
                booking.Id,
                now.AddHours(10).AddMinutes(index),
                0)));
        SavedRoute = route;
        return route;
    }

    public void Reset(
        params Booking[] bookings)
    {
        Reset(bookings, 100m, 1m);
    }

    public void Reset(
        Booking[] bookings,
        decimal maxLoadKg,
        decimal cargoVolumeM3)
    {
        _bookings.Clear();
        _bookings.AddRange(bookings);
        History.Clear();
        SavedRoute = null;
        _vehicle = new Vehicle("MANUAL", maxLoadKg, cargoVolumeM3);
        Shift = new DriverShift(
            "customer-test-id",
            new DateOnly(2026, 12, 15),
            new TimeOnly(9, 0),
            new TimeOnly(17, 0),
            _vehicle.Id);
    }

    public Task<IReadOnlyList<Booking>> ListScheduledPickupsAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Booking>>(_bookings
            .Where(booking =>
                booking.PickupDate == pickupDate && booking.Status == BookingStatus.Scheduled)
            .OrderBy(booking => booking.Reference)
            .ToArray());

    public Task<IReadOnlyList<ManualRouteDriverOption>> ListWorkingDriversAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ManualRouteDriverOption> drivers = Shift is not null
            && Shift.ShiftDate == pickupDate
            && _vehicle.IsAvailable
                ? [new(
                    Shift.DriverId,
                    "Sam Driver",
                    _vehicle.Id,
                    _vehicle.Registration,
                    _vehicle.MaxLoadKg,
                    _vehicle.CargoVolumeM3)]
                : [];
        return Task.FromResult(drivers);
    }

    public Task<IReadOnlyList<ManualRouteView>> ListRoutesForDateAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ManualRouteView> routes = SavedRoute?.PickupDate == pickupDate
            ? [BuildView(SavedRoute)]
            : [];
        return Task.FromResult(routes);
    }

    public Task<ManualRouteView?> GetDriverRouteAsync(
        string driverId,
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        Task.FromResult<ManualRouteView?>(
            SavedRoute?.DriverId == driverId && SavedRoute.PickupDate == pickupDate
                && SavedRoute.Status == RouteStatus.Approved
                ? BuildView(SavedRoute)
                : null);

    public Task<ManualRouteAssignmentData> GetAssignmentDataAsync(
        string driverId,
        DateOnly pickupDate,
        IReadOnlyCollection<Guid> bookingIds,
        CancellationToken cancellationToken)
    {
        var existingBookings = SavedRoute is null
            ? []
            : _bookings.Where(booking => SavedRoute.Stops.Any(stop =>
                stop.BookingId == booking.Id && stop.IsActive)).ToArray();
        return Task.FromResult(new ManualRouteAssignmentData(
            Shift?.DriverId == driverId && Shift.ShiftDate == pickupDate ? Shift : null,
            Shift?.DriverId == driverId && Shift.ShiftDate == pickupDate ? _vehicle : null,
            SavedRoute?.DriverId == driverId && SavedRoute.PickupDate == pickupDate
                ? SavedRoute
                : null,
            _bookings.Where(booking => bookingIds.Contains(booking.Id)).ToArray(),
            existingBookings));
    }

    public Task<Route?> FindRouteForUpdateAsync(Guid routeId, CancellationToken cancellationToken) =>
        Task.FromResult(SavedRoute?.Id == routeId ? SavedRoute : null);

    public Task SaveAssignmentAsync(
        Route route,
        IReadOnlyList<BookingStatusHistory> history,
        CancellationToken cancellationToken)
    {
        SavedRoute = route;
        History.AddRange(history);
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
            SavedRoute?.Id == routeId
                ? new(
                    SavedRoute,
                    _vehicle,
                    _bookings.Where(booking =>
                        SavedRoute.Stops.Any(stop => stop.BookingId == booking.Id && stop.IsActive))
                        .ToArray())
                : null);

    public Task SaveApprovedRouteAsync(
        Route route,
        IReadOnlyList<BookingStatusHistory> history,
        CancellationToken cancellationToken)
    {
        SavedRoute = route;
        History.AddRange(history);
        return Task.CompletedTask;
    }

    public Task<DriverStopUpdateData?> GetDriverStopForUpdateAsync(
        string driverId,
        DateOnly pickupDate,
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var stop = SavedRoute?.DriverId == driverId
            && SavedRoute.PickupDate == pickupDate
            && SavedRoute.Status == RouteStatus.Approved
            ? SavedRoute.Stops.SingleOrDefault(item =>
                item.BookingId == bookingId && item.IsActive)
            : null;
        var booking = stop is null
            ? null
            : _bookings.SingleOrDefault(item => item.Id == bookingId);
        return Task.FromResult(
            stop is null || booking is null
                ? null
                : new DriverStopUpdateData(stop, booking));
    }

    public Task SaveDriverStopAsync(
        DriverStopUpdateData data,
        BookingStatusHistory? history,
        CancellationToken cancellationToken)
    {
        if (history is not null)
        {
            History.Add(history);
        }

        return Task.CompletedTask;
    }

    private ManualRouteView BuildView(Route route)
    {
        var stops = route.Stops
            .Where(stop => stop.IsActive)
            .OrderBy(stop => stop.SequenceNumber)
            .Select(stop =>
            {
                var booking = _bookings.Single(item => item.Id == stop.BookingId);
                return new ManualRouteStop(
                    booking.Id,
                    booking.Reference,
                    booking.Address,
                    booking.AccessNotes,
                    booking.Suburb,
                    booking.Slot,
                    BookingStatusNames.Format(booking.Status),
                    stop.SequenceNumber,
                    booking.Latitude,
                    booking.Longitude,
                    stop.ArrivedAt,
                    stop.PlannedArrivalAt,
                    stop.WaitingTimeSeconds,
                    booking.FailureReason is { } reason
                        ? PickupFailureReasonNames.Format(reason)
                        : null,
                    booking.FailureNote,
                    booking.Items.Select(item =>
                        new ManualRouteItem(item.SizePreset, item.WeightKg)).ToArray());
            })
            .ToArray();
        return new(
            route.Id,
            route.DriverId,
            "Sam Driver",
            route.PickupDate,
            route.VehicleId,
            _vehicle.Registration,
            route.Status.ToString(),
            route.PlannedDepartureAt,
            route.TotalTravelTimeSeconds,
            route.TotalWaitingTimeSeconds,
            stops);
    }
}
