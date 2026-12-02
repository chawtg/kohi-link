using System.Net;
using System.Net.Http.Json;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Identity;

namespace KohiLink.Api.IntegrationTests;

public sealed class CoordinatorBookingTests :
    IClassFixture<CustomerBookingTests.CustomerBookingApplicationFactory>
{
    private readonly CustomerBookingTests.CustomerBookingApplicationFactory _factory;

    public CoordinatorBookingTests(CustomerBookingTests.CustomerBookingApplicationFactory factory)
    {
        _factory = factory;
        _factory.Store.ResetCoordinatorBookings();
        _factory.Notifications.Reset();
    }

    [Fact]
    public async Task ListBookings_StatusDateAndAreaFilters_ReturnOnlyMatchingPickup()
    {
        var matchingBooking = CreateBooking(
            BookingStatus.Requested,
            new DateOnly(2026, 12, 15),
            "Mount Eden",
            "KL-REQUEST1");
        _factory.Store.ResetCoordinatorBookings(
            matchingBooking,
            CreateBooking(
                BookingStatus.Scheduled,
                new DateOnly(2026, 12, 15),
                "Mount Eden",
                "KL-SCHEDULED"),
            CreateBooking(
                BookingStatus.Requested,
                new DateOnly(2026, 12, 16),
                "Mount Eden",
                "KL-OTHERDAT"),
            CreateBooking(
                BookingStatus.Requested,
                new DateOnly(2026, 12, 15),
                "Grey Lynn",
                "KL-OTHERAREA"));
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.GetAsync(
            "/api/coordinator/bookings?status=Requested&pickupDate=2026-12-15&area=Mount%20Eden");
        var bookings = await response.Content.ReadFromJsonAsync<List<CoordinatorBookingListItem>>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([matchingBooking.Id], bookings?.Select(booking => booking.Id));
    }

    [Fact]
    public async Task GetBooking_CoordinatorOpensPickup_ReturnsRequiredDetailsAndItems()
    {
        var booking = CreateBooking(
            BookingStatus.Requested,
            new DateOnly(2026, 12, 15),
            "Mount Eden",
            "KL-DETAIL01");
        _factory.Store.ResetCoordinatorBookings(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.GetAsync($"/api/coordinator/bookings/{booking.Id}");
        var details = await response.Content.ReadFromJsonAsync<CoordinatorBookingDetails>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(booking.Address, details?.Address);
        Assert.Equal(booking.AccessNotes, details?.AccessNotes);
        Assert.Equal(booking.PickupDate, details?.PickupDate);
        Assert.Equal(booking.Slot, details?.Slot);
        Assert.Equal(booking.ContactNumber, details?.ContactNumber);
        Assert.Collection(details!.Items, item =>
        {
            Assert.Equal("Small", item.SizePreset);
            Assert.Equal(1.25m, item.WeightKg);
        });
    }

    [Fact]
    public async Task GetBookingHistory_Coordinator_ReturnsChronologicalEntriesAndCannotBeChanged()
    {
        var booking = CreateBooking(
            BookingStatus.Requested,
            new DateOnly(2026, 12, 15),
            "Mount Eden",
            "KL-HISTORY01");
        _factory.Store.ResetCoordinatorBookings(booking);
        var start = new DateTimeOffset(2026, 12, 1, 21, 0, 0, TimeSpan.Zero);
        _factory.Store.History.AddRange(
        [
            new BookingStatusHistory(
                booking.Id,
                BookingStatus.Requested,
                BookingStatus.Scheduled,
                "coordinator-test-id",
                start),
            new BookingStatusHistory(
                booking.Id,
                BookingStatus.Scheduled,
                BookingStatus.Assigned,
                "coordinator-test-id",
                start.AddMinutes(1)),
            new BookingStatusHistory(
                booking.Id,
                BookingStatus.Assigned,
                BookingStatus.EnRoute,
                "driver-test-id",
                start.AddMinutes(2)),
            new BookingStatusHistory(
                booking.Id,
                BookingStatus.EnRoute,
                BookingStatus.Collected,
                "driver-test-id",
                start.AddMinutes(3))
        ]);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.GetAsync(
            $"/api/coordinator/bookings/{booking.Id}/history");
        var history = await response.Content
            .ReadFromJsonAsync<List<CoordinatorBookingStatusHistoryEntry>>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Collection(
            history!,
            entry =>
            {
                Assert.Equal("Requested", entry.FromStatus);
                Assert.Equal("Scheduled", entry.ToStatus);
                Assert.Equal("Test Coordinator", entry.ChangedBy);
                Assert.Equal(start, entry.ChangedAt);
            },
            entry =>
            {
                Assert.Equal("Scheduled", entry.FromStatus);
                Assert.Equal("Assigned", entry.ToStatus);
                Assert.Equal("Test Coordinator", entry.ChangedBy);
                Assert.Equal(start.AddMinutes(1), entry.ChangedAt);
            },
            entry =>
            {
                Assert.Equal("Assigned", entry.FromStatus);
                Assert.Equal("En route", entry.ToStatus);
                Assert.Equal("Test Driver", entry.ChangedBy);
                Assert.Equal(start.AddMinutes(2), entry.ChangedAt);
            },
            entry =>
            {
                Assert.Equal("En route", entry.FromStatus);
                Assert.Equal("Collected", entry.ToStatus);
                Assert.Equal("Test Driver", entry.ChangedBy);
                Assert.Equal(start.AddMinutes(3), entry.ChangedAt);
            });

        var deleteResponse = await client.DeleteAsync(
            $"/api/coordinator/bookings/{booking.Id}/history");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleteResponse.StatusCode);
    }

    [Theory]
    [InlineData(BookingStatus.Requested)]
    [InlineData(BookingStatus.Rescheduled)]
    public async Task AcceptBooking_RequestedOrRescheduled_ChangesStatusAndRecordsHistory(
        BookingStatus initialStatus)
    {
        var booking = CreateBooking(
            initialStatus,
            new DateOnly(2026, 12, 15),
            "Mount Eden",
            "KL-ACCEPT01");
        _factory.Store.ResetCoordinatorBookings(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsync(
            $"/api/coordinator/bookings/{booking.Id}/accept",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BookingStatus.Scheduled, booking.Status);
        Assert.Equal([BookingStatus.Scheduled], _factory.Notifications.NotifiedStatuses);
        Assert.Equal(
            initialStatus == BookingStatus.Requested ? 1 : 2,
            booking.RowVersion);
        var history = Assert.Single(_factory.Store.History);
        Assert.Equal(initialStatus, history.FromStatus);
        Assert.Equal(BookingStatus.Scheduled, history.ToStatus);
        Assert.Equal("customer-test-id", history.ChangedById);
    }

    [Fact]
    public async Task AcceptBooking_AssignedBooking_ReturnsConflictWithoutChangingIt()
    {
        var booking = CreateBooking(
            BookingStatus.Assigned,
            new DateOnly(2026, 12, 15),
            "Mount Eden",
            "KL-ACCEPT02");
        _factory.Store.ResetCoordinatorBookings(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsync(
            $"/api/coordinator/bookings/{booking.Id}/accept",
            null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(BookingStatus.Assigned, booking.Status);
        Assert.Empty(_factory.Store.History);
        Assert.Empty(_factory.Notifications.NotifiedStatuses);

        var historyResponse = await client.GetAsync(
            $"/api/coordinator/bookings/{booking.Id}/history");
        var history = await historyResponse.Content
            .ReadFromJsonAsync<List<CoordinatorBookingStatusHistoryEntry>>();

        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        Assert.Empty(history!);
    }

    [Fact]
    public async Task AcceptBooking_ScheduledRetry_IsSuccessfulNoOpWithoutAdditionalHistory()
    {
        var booking = CreateBooking(
            BookingStatus.Scheduled,
            new DateOnly(2026, 12, 15),
            "Mount Eden",
            "KL-ACCEPT03");
        _factory.Store.ResetCoordinatorBookings(booking);
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsync(
            $"/api/coordinator/bookings/{booking.Id}/accept",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, booking.RowVersion);
        Assert.Empty(_factory.Store.History);
        Assert.Empty(_factory.Notifications.NotifiedStatuses);
    }

    [Fact]
    public async Task ListBookings_CustomerAccessDenied()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/coordinator/bookings");
        var historyResponse = await client.GetAsync(
            $"/api/coordinator/bookings/{Guid.NewGuid()}/history");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, historyResponse.StatusCode);
    }

    private static Booking CreateBooking(
        BookingStatus status,
        DateOnly pickupDate,
        string suburb,
        string reference)
    {
        var booking = new Booking(
            reference,
            "customer-test-id",
            "12 Queen Street, Auckland",
            "Call on arrival",
            suburb,
            -36.8485,
            174.7633,
            pickupDate,
            "Morning",
            "+64210000000",
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            [new BookingItem("Small", 1.25m, 30, 20, 10)]);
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
        }

        return booking;
    }

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
