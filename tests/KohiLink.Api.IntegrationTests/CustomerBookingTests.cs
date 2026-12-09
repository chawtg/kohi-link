using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using KohiLink.Api.Endpoints;
using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Routing;
using KohiLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KohiLink.Api.IntegrationTests;

public sealed class CustomerBookingTests : IClassFixture<CustomerBookingTests.CustomerBookingApplicationFactory>
{
    private readonly CustomerBookingApplicationFactory _factory;

    public CustomerBookingTests(CustomerBookingApplicationFactory factory)
    {
        _factory = factory;
        _factory.Store.Booking = null;
        _factory.Store.ResetCoordinatorBookings();
        _factory.Store.CustomerBookings.Clear();
        _factory.BookingReader.Bookings = [];
        _factory.BookingReader.CustomerId = null;
        _factory.Geocoder.Reset();
        _factory.Geocoder.Status = AddressLookupStatus.Found;
        _factory.Geocoder.Unavailable = false;
        _factory.Notifications.Reset();
        _factory.Clock.UtcNow = new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task CreateBooking_CustomerSubmitsValidRequest_ReturnsRequestedBookingReference()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync("/api/bookings", ValidRequest);
        var result = await response.Content.ReadFromJsonAsync<CreateBookingResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.StartsWith("KL-", result?.Reference);
        Assert.Equal("Requested", result?.Status);
        Assert.Equal(BookingStatus.Requested, _factory.Store.Booking?.Status);
        Assert.Equal("customer-test-id", _factory.Store.Booking?.CustomerId);
        var item = Assert.Single(_factory.Store.Booking!.Items);
        Assert.Equal(30, item.LengthCm);
        Assert.Equal(20, item.WidthCm);
        Assert.Equal(15, item.HeightCm);
    }

    [Fact]
    public async Task GetBookingConfiguration_CustomerReceivesConfiguredLimitsAndDimensions()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/bookings/config");
        var configuration = await response.Content.ReadFromJsonAsync<BookingConfigurationResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0.1m, configuration?.MinItemWeightKg);
        Assert.Equal(30m, configuration?.MaxItemWeightKg);
        Assert.Equal(
            [
                new BookingSizePresetResponse("Small", 30, 20, 15),
                new BookingSizePresetResponse("Medium", 40, 30, 25),
                new BookingSizePresetResponse("Large", 60, 40, 40),
                new BookingSizePresetResponse("ExtraLarge", 70, 45, 45)
            ],
            configuration?.SizePresets);
    }

    [Fact]
    public async Task GetBookingConfiguration_AnonymousRequest_ReturnsUnauthorised()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/bookings/config");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetPickupAddressSuggestions_CustomerReceivesServiceAreaSuggestions()
    {
        _factory.Geocoder.Suggestions =
        [
            new AddressSuggestion("14 Queen Street, Warkworth, Auckland Region, New Zealand"),
            new AddressSuggestion("3 King Street, Pukekohe, Auckland Region, New Zealand"),
            new AddressSuggestion("8 Ocean View Road, Waiheke Island, Auckland Region, New Zealand")
        ];
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings/address-suggestions",
            new AddressSuggestionsRequest("Warkworth"));
        var result = await response.Content.ReadFromJsonAsync<AddressSuggestionsResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, result?.Suggestions.Count);
        Assert.Equal(1, _factory.Geocoder.SuggestionsCallCount);
    }

    [Fact]
    public async Task GetPickupAddressSuggestions_AnonymousRequest_ReturnsUnauthorisedWithoutGeocoding()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/bookings/address-suggestions",
            new AddressSuggestionsRequest("Auckland"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, _factory.Geocoder.SuggestionsCallCount);
    }

    [Fact]
    public async Task GetPickupAddressSuggestions_GeocodingUnavailable_ReturnsServiceUnavailable()
    {
        _factory.Geocoder.Unavailable = true;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings/address-suggestions",
            new AddressSuggestionsRequest("Auckland"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task ValidatePickupAddress_OutsideServiceArea_ReturnsOutsideStatus()
    {
        _factory.Geocoder.Status = AddressLookupStatus.OutsideServiceArea;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings/address-validation",
            new AddressValidationRequest("1 Lambton Quay, Wellington"));
        var result = await response.Content.ReadFromJsonAsync<AddressValidationResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("outsideServiceArea", result?.Status);
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task ValidatePickupAddress_UnrecognisedAddress_ReturnsNotFoundStatus()
    {
        _factory.Geocoder.Status = AddressLookupStatus.NotFound;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings/address-validation",
            new AddressValidationRequest("Unknown Street, Auckland"));
        var result = await response.Content.ReadFromJsonAsync<AddressValidationResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("notFound", result?.Status);
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_AnonymousRequest_ReturnsUnauthorisedWithoutGeocoding()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/bookings", ValidRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, _factory.Geocoder.CallCount);
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_NonCustomerRequest_ReturnsForbiddenWithoutSaving()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Driver);

        var response = await client.PostAsJsonAsync("/api/bookings", ValidRequest);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_WeightAboveLimit_ReturnsValidationProblem()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings",
            ValidRequest with { Items = [new BookingItemInput("Small", 30.1m)] });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "Maximum weight per item is 30 kg",
            body.RootElement.GetProperty("errors").GetProperty("items[0]")[0].GetString());
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_ZeroWeight_ReturnsValidationProblem()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings",
            ValidRequest with { Items = [new BookingItemInput("Small", 0m)] });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "Minimum weight per item is 0.1 kg.",
            body.RootElement.GetProperty("errors").GetProperty("items[0]")[0].GetString());
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_WithoutSlot_ReturnsRequiredSlotProblem()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings",
            ValidRequest with { Slot = null });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "Choose morning or afternoon",
            body.RootElement.GetProperty("errors").GetProperty("slot")[0].GetString());
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_DateLessThan48HoursAhead_ReturnsLeadTimeProblem()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            "/api/bookings",
            ValidRequest with { PickupDate = new DateOnly(2026, 12, 8) });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "Pickups must be booked at least 48 hours ahead",
            body.RootElement.GetProperty("errors").GetProperty("pickupDate")[0].GetString());
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_AddressOutsideServiceArea_ReturnsAddressProblemWithoutSaving()
    {
        _factory.Geocoder.Status = AddressLookupStatus.OutsideServiceArea;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync("/api/bookings", ValidRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "We currently only collect within Auckland.",
            body.RootElement.GetProperty("errors").GetProperty("address")[0].GetString());
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task CreateBooking_GeocodingUnavailable_ReturnsServiceUnavailableWithoutSaving()
    {
        _factory.Geocoder.Unavailable = true;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync("/api/bookings", ValidRequest);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Null(_factory.Store.Booking);
    }

    [Fact]
    public async Task ListCustomerBookings_CustomerGetsCurrentStatusesAndOnlyTheirBookings()
    {
        _factory.BookingReader.Bookings =
        [
            new CustomerBookingSummary(
                "KL-12345678",
                new DateOnly(2026, 12, 10),
                "Afternoon",
                BookingStatus.Collected),
            new CustomerBookingSummary(
                "KL-87654321",
                new DateOnly(2026, 12, 9),
                "Morning",
                BookingStatus.Assigned)
        ];
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/bookings");
        var bookings = await response.Content.ReadFromJsonAsync<CustomerBookingResponse[]>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Collection(
            bookings!,
            booking =>
            {
                Assert.Equal("KL-12345678", booking.Reference);
                Assert.Equal(new DateOnly(2026, 12, 10), booking.PickupDate);
                Assert.Equal("Afternoon", booking.Slot);
                Assert.Equal("Collected", booking.Status);
            },
            booking =>
            {
                Assert.Equal("KL-87654321", booking.Reference);
                Assert.Equal("Assigned", booking.Status);
            });
        Assert.Equal("customer-test-id", _factory.BookingReader.CustomerId);
    }

    [Theory]
    [InlineData(BookingStatus.Requested)]
    [InlineData(BookingStatus.Scheduled)]
    [InlineData(BookingStatus.Assigned)]
    [InlineData(BookingStatus.Rescheduled)]
    public async Task CancelBooking_EligibleStatusAndAtCutoff_CancelsAndAppearsInCoordinatorList(
        BookingStatus initialStatus)
    {
        var booking = CreateCancellableBooking(initialStatus);
        _factory.Clock.UtcNow = new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero);
        _factory.Store.ResetCoordinatorBookings(booking);
        _factory.Store.CustomerBookings.Add(booking);
        using var customerClient = _factory.CreateClient();
        await SignInAsAsync(customerClient, IdentityRoles.Customer);

        var response = await customerClient.PostAsync(
            $"/api/bookings/{booking.Reference}/cancel",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal([BookingStatus.Cancelled], _factory.Notifications.NotifiedStatuses);
        var history = Assert.Single(_factory.Store.History);
        Assert.Equal(initialStatus, history.FromStatus);
        Assert.Equal(BookingStatus.Cancelled, history.ToStatus);
        Assert.Equal("customer-test-id", history.ChangedById);

        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        var historyResponse = await coordinatorClient.GetAsync(
            $"/api/coordinator/bookings/{booking.Id}/history");
        var visibleHistory = await historyResponse.Content
            .ReadFromJsonAsync<List<CoordinatorBookingStatusHistoryEntry>>();

        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var visibleCancellation = Assert.Single(visibleHistory!);
        Assert.Equal("Test Customer", visibleCancellation.ChangedBy);
        Assert.Equal("Cancelled", visibleCancellation.ToStatus);

        var retryResponse = await customerClient.PostAsync(
            $"/api/bookings/{booking.Reference}/cancel",
            null);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Single(_factory.Store.History);
        Assert.Equal([BookingStatus.Cancelled], _factory.Notifications.NotifiedStatuses);

        var listResponse = await coordinatorClient.GetAsync(
            "/api/coordinator/bookings?status=Cancelled");
        var bookings = await listResponse.Content
            .ReadFromJsonAsync<List<CoordinatorBookingListItem>>();

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listedBooking = Assert.Single(bookings!);
        Assert.Equal(booking.Id, listedBooking.Id);
        Assert.Equal("Cancelled", listedBooking.Status);
    }

    [Fact]
    public async Task CancelBooking_NotificationUnavailable_StatusIsSavedAndFailureIsLogged()
    {
        var booking = CreateCancellableBooking(BookingStatus.Scheduled);
        _factory.Store.CustomerBookings.Add(booking);
        _factory.Notifications.IsUnavailable = true;
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsync(
            $"/api/bookings/{booking.Reference}/cancel",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Contains(booking.Reference, _factory.Notifications.FailedReferences);
    }

    [Theory]
    [InlineData(BookingStatus.Requested)]
    [InlineData(BookingStatus.Scheduled)]
    [InlineData(BookingStatus.Assigned)]
    [InlineData(BookingStatus.Failed)]
    public async Task RescheduleBooking_EligibleStatus_ChangesPickupAndCanBeAccepted(
        BookingStatus initialStatus)
    {
        var booking = CreateCancellableBooking(initialStatus);
        _factory.Store.CustomerBookings.Add(booking);
        _factory.Store.ResetCoordinatorBookings(booking);
        using var customerClient = _factory.CreateClient();
        await SignInAsAsync(customerClient, IdentityRoles.Customer);

        var response = await customerClient.PostAsJsonAsync(
            $"/api/bookings/{booking.Reference}/reschedule",
            new RescheduleCustomerBookingRequest(new DateOnly(2026, 12, 10), "Afternoon"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BookingStatus.Rescheduled, booking.Status);
        Assert.Equal(new DateOnly(2026, 12, 10), booking.PickupDate);
        Assert.Equal("Afternoon", booking.Slot);
        Assert.Contains(_factory.Store.RescheduledBookings, item => item == booking.Id);
        var rescheduleHistory = Assert.Single(_factory.Store.History);
        Assert.Equal(initialStatus, rescheduleHistory.FromStatus);
        Assert.Equal(BookingStatus.Rescheduled, rescheduleHistory.ToStatus);
        Assert.Equal("customer-test-id", rescheduleHistory.ChangedById);

        using var coordinatorClient = _factory.CreateClient();
        await SignInAsAsync(coordinatorClient, IdentityRoles.Coordinator);
        var listResponse = await coordinatorClient.GetAsync(
            "/api/coordinator/bookings?status=Rescheduled");
        var listedBookings = await listResponse.Content
            .ReadFromJsonAsync<List<CoordinatorBookingListItem>>();
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listedBooking = Assert.Single(listedBookings!);
        Assert.Equal(booking.Id, listedBooking.Id);

        var acceptResponse = await coordinatorClient.PostAsync(
            $"/api/coordinator/bookings/{booking.Id}/accept",
            null);
        Assert.Equal(HttpStatusCode.OK, acceptResponse.StatusCode);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
        Assert.Collection(
            _factory.Store.History,
            entry => Assert.Equal(BookingStatus.Rescheduled, entry.ToStatus),
            entry => Assert.Equal(BookingStatus.Scheduled, entry.ToStatus));
    }

    [Fact]
    public async Task RescheduleBooking_ExistingPickupPastCutoff_ReturnsCoordinatorMessage()
    {
        var booking = CreateCancellableBooking(BookingStatus.Scheduled);
        _factory.Store.CustomerBookings.Add(booking);
        _factory.Clock.UtcNow = new DateTimeOffset(2026, 12, 6, 20, 1, 0, TimeSpan.Zero);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            $"/api/bookings/{booking.Reference}/reschedule",
            new RescheduleCustomerBookingRequest(new DateOnly(2026, 12, 10), "Morning"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Please contact the coordinator", body.RootElement.GetProperty("detail").GetString());
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
        Assert.Empty(_factory.Store.History);
    }

    [Fact]
    public async Task RescheduleBooking_NewPickupLessThan48HoursAhead_ReturnsBookingLeadTimeMessage()
    {
        var booking = CreateCancellableBooking(BookingStatus.Requested);
        _factory.Store.CustomerBookings.Add(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsJsonAsync(
            $"/api/bookings/{booking.Reference}/reschedule",
            new RescheduleCustomerBookingRequest(new DateOnly(2026, 12, 8), "Morning"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            "Pickups must be booked at least 48 hours ahead",
            body.RootElement.GetProperty("detail").GetString());
        Assert.Equal(BookingStatus.Requested, booking.Status);
        Assert.Empty(_factory.Store.History);
    }

    [Fact]
    public async Task ListCustomerBookings_AfterCutoff_HidesRescheduleAndShowsCoordinatorMessage()
    {
        _factory.Clock.UtcNow = new DateTimeOffset(2026, 12, 6, 20, 1, 0, TimeSpan.Zero);
        _factory.BookingReader.Bookings =
        [
            new CustomerBookingSummary(
                "KL-TOOLATE1",
                new DateOnly(2026, 12, 9),
                "Morning",
                BookingStatus.Assigned)
        ];
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/bookings");
        var bookings = await response.Content.ReadFromJsonAsync<CustomerBookingResponse[]>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var booking = Assert.Single(bookings!);
        Assert.False(booking.CanReschedule);
        Assert.Contains("Please contact the coordinator", booking.ReschedulingUnavailableMessage!);
    }

    [Fact]
    public async Task CancelBooking_OneMinuteAfterCutoff_ReturnsConflictWithoutChangingBooking()
    {
        var booking = CreateCancellableBooking(BookingStatus.Scheduled);
        _factory.Clock.UtcNow = new DateTimeOffset(2026, 12, 6, 20, 1, 0, TimeSpan.Zero);
        _factory.Store.CustomerBookings.Add(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsync(
            $"/api/bookings/{booking.Reference}/cancel",
            null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
        Assert.Empty(_factory.Store.History);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains(
            "Please contact the coordinator",
            body.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ListCustomerBookings_AfterCutoff_HidesCancelAndShowsCoordinatorMessage()
    {
        _factory.Clock.UtcNow = new DateTimeOffset(2026, 12, 6, 20, 1, 0, TimeSpan.Zero);
        _factory.BookingReader.Bookings =
        [
            new CustomerBookingSummary(
                "KL-TOOLATE1",
                new DateOnly(2026, 12, 9),
                "Morning",
                BookingStatus.Requested)
        ];
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/bookings");
        var bookings = await response.Content.ReadFromJsonAsync<CustomerBookingResponse[]>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var booking = Assert.Single(bookings!);
        Assert.False(booking.CanCancel);
        Assert.Contains("Please contact the coordinator", booking.CancellationUnavailableMessage!);
    }

    [Fact]
    public async Task CancelBooking_FailedBooking_IsNotAvailableToCustomer()
    {
        var booking = CreateCancellableBooking(BookingStatus.Failed);
        _factory.Store.CustomerBookings.Add(booking);
        _factory.BookingReader.Bookings =
        [
            new CustomerBookingSummary(
                booking.Reference,
                booking.PickupDate,
                booking.Slot,
                booking.Status)
        ];
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var listResponse = await client.GetAsync("/api/bookings");
        var customerBookings = await listResponse.Content
            .ReadFromJsonAsync<CustomerBookingResponse[]>();
        var response = await client.PostAsync(
            $"/api/bookings/{booking.Reference}/cancel",
            null);

        var customerBooking = Assert.Single(customerBookings!);
        Assert.False(customerBooking.CanCancel);
        Assert.Contains("reschedule", customerBooking.CancellationUnavailableMessage!);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(BookingStatus.Failed, booking.Status);
        Assert.Empty(_factory.Store.History);
    }

    [Fact]
    public async Task CancelBooking_AnotherCustomersBooking_ReturnsNotFound()
    {
        var booking = CreateCancellableBooking(
            BookingStatus.Requested,
            customerId: "another-customer");
        _factory.Store.CustomerBookings.Add(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.PostAsync(
            $"/api/bookings/{booking.Reference}/cancel",
            null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(BookingStatus.Requested, booking.Status);
        Assert.Empty(_factory.Store.History);
    }

    [Fact]
    public async Task ListCustomerBookings_AnonymousRequest_ReturnsUnauthorised()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/bookings");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListCustomerBookings_NonCustomerRequest_ReturnsForbidden()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Driver);

        var response = await client.GetAsync("/api/bookings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListCustomerBookings_AllowedFrontendOrigin_AllowsCookieCredentials()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/bookings");
        preflight.Headers.Add("Origin", "http://localhost:5173");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        var preflightResponse = await client.SendAsync(preflight);

        Assert.Equal(HttpStatusCode.NoContent, preflightResponse.StatusCode);
        Assert.Equal(
            "http://localhost:5173",
            Assert.Single(preflightResponse.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal(
            "true",
            Assert.Single(preflightResponse.Headers.GetValues("Access-Control-Allow-Credentials")));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/bookings");
        request.Headers.Add("Origin", "http://localhost:5173");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "true",
            Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
    }

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static CreateBookingRequest ValidRequest =>
        new(
            "12 Queen Street, Auckland",
            "Call on arrival",
            new DateOnly(2026, 12, 9),
            "Morning",
            "+64210000000",
            [new BookingItemInput("Small", 30m)]);

    private static Booking CreateCancellableBooking(
        BookingStatus status,
        string customerId = "customer-test-id")
    {
        var booking = new Booking(
            "KL-CANCEL01",
            customerId,
            "12 Queen Street, Auckland",
            null,
            "Auckland Central",
            -36.8485,
            174.7633,
            new DateOnly(2026, 12, 9),
            "Morning",
            "+64210000000",
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            [new BookingItem("Small", 1m, 30, 20, 10)]);
        switch (status)
        {
            case BookingStatus.Scheduled:
            case BookingStatus.Rescheduled:
                booking.ChangeStatus(status);
                break;
            case BookingStatus.Assigned:
                booking.ChangeStatus(BookingStatus.Scheduled);
                booking.ChangeStatus(BookingStatus.Assigned);
                break;
            case BookingStatus.Failed:
                booking.ChangeStatus(BookingStatus.Scheduled);
                booking.ChangeStatus(BookingStatus.Assigned);
                booking.ChangeStatus(BookingStatus.EnRoute);
                booking.MarkFailed(PickupFailureReason.CustomerNotAvailable, null);
                break;
        }

        return booking;
    }

    public sealed class CustomerBookingApplicationFactory : WebApplicationFactory<Program>
    {
        public RecordingBookingStore Store { get; } = new();
        public RecordingCustomerBookingReader BookingReader { get; } = new();
        public RecordingManualRouteStore RouteStore { get; } = new();
        public RecordingRouteSuggestionStore SuggestionStore { get; } = new();
        public RecordingRoutePlanner RoutePlanner { get; } = new();
        public RecordingAddressGeocoder Geocoder { get; } = new();
        public RecordingStatusNotificationService Notifications { get; } = new();
        public MutableTimeProvider Clock { get; } = new(
            new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=localhost;Database=kohilink;Username=kohilink",
                    ["Cors:AllowedOrigins:0"] = "http://localhost:5173"
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IBookingStore>();
                services.RemoveAll<ICustomerBookingReader>();
                services.RemoveAll<ICustomerBookingStore>();
                services.RemoveAll<ICoordinatorBookingStore>();
                services.RemoveAll<IManualRouteStore>();
                services.RemoveAll<IRouteSuggestionStore>();
                services.RemoveAll<IRoutePlanner>();
                services.RemoveAll<IAddressGeocoder>();
                services.RemoveAll<IBookingStatusNotificationService>();
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<IBookingStore>(Store);
                services.AddSingleton<ICustomerBookingReader>(BookingReader);
                services.AddSingleton<ICustomerBookingStore>(Store);
                services.AddSingleton<ICoordinatorBookingStore>(Store);
                services.AddSingleton<IManualRouteStore>(RouteStore);
                services.AddSingleton<IRouteSuggestionStore>(SuggestionStore);
                services.AddSingleton<IRoutePlanner>(RoutePlanner);
                services.AddSingleton<IAddressGeocoder>(Geocoder);
                services.AddSingleton<IBookingStatusNotificationService>(Notifications);
                services.AddSingleton<TimeProvider>(Clock);
                services.AddSingleton<IStartupFilter, CustomerBookingTestStartupFilter>();
            });
        }
    }

    public sealed class RecordingStatusNotificationService : IBookingStatusNotificationService
    {
        public List<BookingStatus> NotifiedStatuses { get; } = [];
        public List<string> FailedReferences { get; } = [];
        public bool IsUnavailable { get; set; }

        public Task NotifyAsync(Booking booking, CancellationToken cancellationToken)
        {
            if (BookingStatusNotificationPolicy.ShouldNotify(booking.Status))
            {
                if (IsUnavailable)
                {
                    FailedReferences.Add(booking.Reference);
                }
                else
                {
                    NotifiedStatuses.Add(booking.Status);
                }
            }

            return Task.CompletedTask;
        }

        public void Reset()
        {
            NotifiedStatuses.Clear();
            FailedReferences.Clear();
            IsUnavailable = false;
        }
    }

    public sealed class RecordingBookingStore :
        IBookingStore,
        ICoordinatorBookingStore,
        ICustomerBookingStore
    {
        private readonly List<Booking> _coordinatorBookings = [];

        public Booking? Booking { get; set; }
        public List<BookingStatusHistory> History { get; } = [];
        public List<Booking> CustomerBookings { get; } = [];
        public List<Guid> RescheduledBookings { get; } = [];

        public Task SaveAsync(Booking booking, CancellationToken cancellationToken)
        {
            Booking = booking;
            return Task.CompletedTask;
        }

        public void ResetCoordinatorBookings(params Booking[] bookings)
        {
            _coordinatorBookings.Clear();
            _coordinatorBookings.AddRange(bookings);
            History.Clear();
        }

        public Task<IReadOnlyList<Booking>> ListAsync(
            BookingStatus? status,
            DateOnly? pickupDate,
            string? suburb,
            CancellationToken cancellationToken)
        {
            IEnumerable<Booking> bookings = _coordinatorBookings;
            if (status.HasValue)
            {
                bookings = bookings.Where(booking => booking.Status == status.Value);
            }

            if (pickupDate.HasValue)
            {
                bookings = bookings.Where(booking => booking.PickupDate == pickupDate.Value);
            }

            if (!string.IsNullOrWhiteSpace(suburb))
            {
                bookings = bookings.Where(booking =>
                    string.Equals(booking.Suburb, suburb, StringComparison.OrdinalIgnoreCase));
            }

            return Task.FromResult<IReadOnlyList<Booking>>(bookings
                .OrderBy(booking => booking.PickupDate)
                .ThenBy(booking => booking.Reference)
                .ToArray());
        }

        public Task<Booking?> FindByIdAsync(Guid bookingId, CancellationToken cancellationToken) =>
            Task.FromResult(_coordinatorBookings.SingleOrDefault(booking => booking.Id == bookingId));

        public Task<IReadOnlyList<CoordinatorBookingStatusHistoryEntry>?> GetStatusHistoryAsync(
            Guid bookingId,
            CancellationToken cancellationToken)
        {
            if (!_coordinatorBookings.Any(booking => booking.Id == bookingId))
            {
                return Task.FromResult<IReadOnlyList<CoordinatorBookingStatusHistoryEntry>?>(null);
            }

            var history = History
                .Where(entry => entry.BookingId == bookingId)
                .OrderBy(entry => entry.ChangedAt)
                .Select(entry => new CoordinatorBookingStatusHistoryEntry(
                    entry.Id,
                    BookingStatusNames.Format(entry.FromStatus),
                    BookingStatusNames.Format(entry.ToStatus),
                    entry.ChangedById switch
                    {
                        "customer-test-id" => "Test Customer",
                        "coordinator-test-id" => "Test Coordinator",
                        "driver-test-id" => "Test Driver",
                        _ => entry.ChangedById
                    },
                    entry.ChangedAt,
                    entry.Note))
                .ToArray();

            return Task.FromResult<IReadOnlyList<CoordinatorBookingStatusHistoryEntry>?>(history);
        }

        public Task<Booking?> FindForCustomerByReferenceAsync(
            string customerId,
            string reference,
            CancellationToken cancellationToken) =>
            Task.FromResult(CustomerBookings.SingleOrDefault(booking =>
                booking.CustomerId == customerId && booking.Reference == reference));

        public Task SaveStatusChangeAsync(
            Booking booking,
            BookingStatusHistory history,
            CancellationToken cancellationToken)
        {
            History.Add(history);
            return Task.CompletedTask;
        }

        public Task SaveRescheduledStatusChangeAsync(
            Booking booking,
            BookingStatusHistory history,
            CancellationToken cancellationToken)
        {
            History.Add(history);
            RescheduledBookings.Add(booking.Id);
            return Task.CompletedTask;
        }
    }

    public sealed class RecordingRouteSuggestionStore : IRouteSuggestionStore
    {
        private IReadOnlyList<Booking> _pickups = [];
        private IReadOnlyList<RoutePlanningDriver> _drivers = [];

        public IReadOnlyList<Route> SavedRoutes { get; private set; } = [];
        public RoutePlanningRun? SavedRun { get; private set; }
        public RoutePlanningRun? FailedRun { get; private set; }
        public CoordinatorRouteSuggestion? LatestSuggestion { get; private set; }
        public int StartedRunCount { get; private set; }
        public bool CanStartRun { get; set; } = true;

        public void Reset(
            IReadOnlyList<Booking>? pickups = null,
            IReadOnlyList<RoutePlanningDriver>? drivers = null)
        {
            _pickups = pickups ?? [];
            _drivers = drivers ?? [];
            SavedRoutes = [];
            SavedRun = null;
            FailedRun = null;
            LatestSuggestion = null;
            StartedRunCount = 0;
            CanStartRun = true;
        }

        public Task<bool> TryStartPlanningRunAsync(
            RoutePlanningRun planningRun,
            int dailyRequestLimit,
            CancellationToken cancellationToken)
        {
            StartedRunCount++;
            return Task.FromResult(CanStartRun);
        }

        public Task<RouteSuggestionData> GetSuggestionDataAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult(new RouteSuggestionData(_pickups, _drivers));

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
            var routesByDriver = _drivers.ToDictionary(driver => driver.DriverId);
            var pickupsById = _pickups.ToDictionary(booking => booking.Id);
            var routeViews = routes.Select(route => new ManualRouteView(
                route.Id,
                route.DriverId,
                routesByDriver[route.DriverId].DriverName,
                route.PickupDate,
                route.VehicleId,
                routesByDriver[route.DriverId].VehicleRegistration,
                route.Status.ToString(),
                route.PlannedDepartureAt,
                route.TotalTravelTimeSeconds,
                route.TotalWaitingTimeSeconds,
                route.Stops.OrderBy(stop => stop.SequenceNumber)
                    .Select(stop =>
                    {
                        var booking = pickupsById[stop.BookingId];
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
                            null,
                            null,
                            booking.Items.Select(item =>
                                new ManualRouteItem(item.SizePreset, item.WeightKg)).ToArray());
                    })
                    .ToArray()))
                .ToArray();
            LatestSuggestion = new(
                planningRun.Id,
                planningRun.PickupDate,
                planningRun.CreatedAt,
                routeViews,
                planningRun.Unassigned
                    .Select(item => new UnassignedPickup(
                        item.BookingId,
                        pickupsById[item.BookingId].Reference,
                        item.Reason))
                    .ToArray());
            return Task.CompletedTask;
        }

        public Task<RouteSuggestionEditData?> GetSuggestionForEditAsync(
            Guid planningRunId,
            CancellationToken cancellationToken) =>
            Task.FromResult<RouteSuggestionEditData?>(
                LatestSuggestion is null
                || SavedRun?.Id != planningRunId
                    ? null
                    : new RouteSuggestionEditData(
                        SavedRun,
                        SavedRoutes,
                        _drivers,
                        _pickups));

        public Task SaveEditedSuggestionAsync(
            Guid previousPlanningRunId,
            RoutePlanningRun planningRun,
            IReadOnlyList<Route> changedRoutes,
            IReadOnlyList<Guid> removedRouteIds,
            IReadOnlyList<RoutePlanningUnassigned> unassigned,
            CancellationToken cancellationToken)
        {
            if (SavedRun?.Id != previousPlanningRunId)
            {
                throw new RoutePlanningConflictException("The route suggestion changed.");
            }

            planningRun.Complete(unassigned);
            SavedRoutes = SavedRoutes
                .Where(route => !removedRouteIds.Contains(route.Id)
                    && changedRoutes.All(changed => changed.Id != route.Id))
                .Concat(changedRoutes)
                .ToArray();
            SavedRun = planningRun;
            var driversById = _drivers.ToDictionary(driver => driver.DriverId);
            var pickupsById = _pickups.ToDictionary(booking => booking.Id);
            var routeViews = SavedRoutes.Select(route => new ManualRouteView(
                route.Id,
                route.DriverId,
                driversById[route.DriverId].DriverName,
                route.PickupDate,
                route.VehicleId,
                driversById[route.DriverId].VehicleRegistration,
                route.Status.ToString(),
                route.PlannedDepartureAt,
                route.TotalTravelTimeSeconds,
                route.TotalWaitingTimeSeconds,
                route.Stops.OrderBy(stop => stop.SequenceNumber)
                    .Select(stop =>
                    {
                        var booking = pickupsById[stop.BookingId];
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
                            null,
                            null,
                            booking.Items.Select(item =>
                                new ManualRouteItem(item.SizePreset, item.WeightKg)).ToArray());
                    })
                    .ToArray()))
                .ToArray();
            LatestSuggestion = new(
                planningRun.Id,
                planningRun.PickupDate,
                planningRun.CreatedAt,
                routeViews,
                planningRun.Unassigned
                    .Select(item => new UnassignedPickup(
                        item.BookingId,
                        pickupsById[item.BookingId].Reference,
                        item.Reason))
                    .ToArray());
            return Task.CompletedTask;
        }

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
            Task.FromResult(LatestSuggestion);

        public Task<CoordinatorRouteSuggestion?> GetLatestSuggestionAsync(
            DateOnly pickupDate,
            CancellationToken cancellationToken) =>
            Task.FromResult(LatestSuggestion);
    }

    public sealed class RecordingRoutePlanner : IRoutePlanner
    {
        public Func<RoutePlanInput, RoutePlanResult>? Plan { get; set; }
        public RoutePlanningUnavailableException? Failure { get; set; }
        public int CallCount { get; private set; }

        public void Reset()
        {
            Plan = null;
            Failure = null;
            CallCount = 0;
        }

        public Task<RoutePlanResult> PlanAsync(
            RoutePlanInput input,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (Failure is not null)
            {
                return Task.FromException<RoutePlanResult>(Failure);
            }

            return Task.FromResult(Plan?.Invoke(input)
                ?? new RoutePlanResult([], input.Pickups.Select(pickup => pickup.Id).ToArray()));
        }
    }

    public sealed class RecordingCustomerBookingReader : ICustomerBookingReader
    {
        public IReadOnlyList<CustomerBookingSummary> Bookings { get; set; } = [];
        public string? CustomerId { get; set; }

        public Task<IReadOnlyList<CustomerBookingSummary>> ListForCustomerAsync(
            string customerId,
            CancellationToken cancellationToken)
        {
            CustomerId = customerId;
            return Task.FromResult(Bookings);
        }

        public Task<CustomerBookingDetailData?> FindDetailsForCustomerAsync(
            string customerId,
            string reference,
            CancellationToken cancellationToken) =>
            Task.FromResult<CustomerBookingDetailData?>(null);
    }

    public sealed class RecordingAddressGeocoder : IAddressGeocoder
    {
        public AddressLookupStatus Status { get; set; } = AddressLookupStatus.Found;
        public bool Unavailable { get; set; }
        public int CallCount { get; private set; }
        public int SuggestionsCallCount { get; private set; }
        public IReadOnlyList<AddressSuggestion> Suggestions { get; set; } = [];

        public void Reset()
        {
            CallCount = 0;
            SuggestionsCallCount = 0;
            Suggestions = [];
        }

        public Task<AddressLookupResult> LocateAsync(
            string address,
            string serviceArea,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (Unavailable)
            {
                return Task.FromException<AddressLookupResult>(
                    new GeocodingUnavailableException("Address lookup is temporarily unavailable."));
            }

            var location = Status == AddressLookupStatus.Found
                ? new GeocodedAddress("Auckland Central", "Auckland", "NZ", -36.8485, 174.7633)
                : null;
            return Task.FromResult(new AddressLookupResult(Status, location));
        }

        public Task<IReadOnlyList<AddressSuggestion>> SuggestAsync(
            string query,
            string serviceArea,
            CancellationToken cancellationToken)
        {
            SuggestionsCallCount++;
            if (Unavailable)
            {
                return Task.FromException<IReadOnlyList<AddressSuggestion>>(
                    new GeocodingUnavailableException("Address lookup is temporarily unavailable."));
            }

            return Task.FromResult(Suggestions);
        }
    }

    public sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}

internal sealed class CustomerBookingTestStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapPost("/test/sign-in/{role}", async (string role, HttpContext context) =>
                {
                    var identity = new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, "customer-test-id"),
                            new Claim(ClaimTypes.Role, role)
                        ],
                        IdentityConstants.ApplicationScheme);
                    await context.SignInAsync(
                        IdentityConstants.ApplicationScheme,
                        new ClaimsPrincipal(identity));
                    return Results.NoContent();
                });
            });
        };
}
