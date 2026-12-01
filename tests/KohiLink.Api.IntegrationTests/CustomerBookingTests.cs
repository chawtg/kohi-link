using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using KohiLink.Api.Endpoints;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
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
        _factory.BookingReader.Bookings = [];
        _factory.BookingReader.CustomerId = null;
        _factory.Geocoder.Reset();
        _factory.Geocoder.Status = AddressLookupStatus.Found;
        _factory.Geocoder.Unavailable = false;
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
            "Pickups are only available in Auckland.",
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

    public sealed class CustomerBookingApplicationFactory : WebApplicationFactory<Program>
    {
        public RecordingBookingStore Store { get; } = new();
        public RecordingCustomerBookingReader BookingReader { get; } = new();
        public RecordingAddressGeocoder Geocoder { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=localhost;Database=kohilink;Username=kohilink"
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IBookingStore>();
                services.RemoveAll<ICustomerBookingReader>();
                services.RemoveAll<ICoordinatorBookingStore>();
                services.RemoveAll<IAddressGeocoder>();
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<IBookingStore>(Store);
                services.AddSingleton<ICustomerBookingReader>(BookingReader);
                services.AddSingleton<ICoordinatorBookingStore>(Store);
                services.AddSingleton<IAddressGeocoder>(Geocoder);
                services.AddSingleton<TimeProvider>(
                    new FixedTimeProvider(new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero)));
                services.AddSingleton<IStartupFilter, CustomerBookingTestStartupFilter>();
            });
        }
    }

    public sealed class RecordingBookingStore : IBookingStore, ICoordinatorBookingStore
    {
        private readonly List<Booking> _coordinatorBookings = [];

        public Booking? Booking { get; set; }
        public List<BookingStatusHistory> History { get; } = [];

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

        public Task SaveStatusChangeAsync(
            Booking booking,
            BookingStatusHistory history,
            CancellationToken cancellationToken)
        {
            History.Add(history);
            return Task.CompletedTask;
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
    }

    public sealed class RecordingAddressGeocoder : IAddressGeocoder
    {
        public AddressLookupStatus Status { get; set; } = AddressLookupStatus.Found;
        public bool Unavailable { get; set; }
        public int CallCount { get; private set; }

        public void Reset() => CallCount = 0;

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
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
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
