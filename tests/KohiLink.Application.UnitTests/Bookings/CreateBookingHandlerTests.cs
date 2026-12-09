using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;

namespace KohiLink.Application.UnitTests.Bookings;

public sealed class CreateBookingHandlerTests
{
    [Fact]
    public async Task HandleAsync_ValidBooking_CreatesRequestedBookingAndReturnsReference()
    {
        var store = new RecordingBookingStore();
        var handler = CreateHandler(store: store);

        var result = await handler.HandleAsync(ValidCommand, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.StartsWith("KL-", result.Reference);
        Assert.Equal(BookingStatus.Requested, store.Booking?.Status);
        var item = Assert.Single(store.Booking!.Items);
        Assert.Equal(30m, item.WeightKg);
        Assert.Equal(30, item.LengthCm);
        Assert.Equal(20, item.WidthCm);
        Assert.Equal(15, item.HeightCm);
        Assert.Equal(174.7633, store.Booking.Longitude, 3);
    }

    [Fact]
    public async Task HandleAsync_WeightAboveLimit_ReturnsExactWeightErrorWithoutGeocodingOrSaving()
    {
        var geocoder = new RecordingAddressGeocoder();
        var store = new RecordingBookingStore();
        var handler = CreateHandler(geocoder, store);

        var result = await handler.HandleAsync(
            ValidCommand with { Items = [new BookingItemInput("Small", 30.1m)] },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Maximum weight per item is 30 kg", result.Errors["items[0]"][0]);
        Assert.False(geocoder.Called);
        Assert.Null(store.Booking);
    }

    [Fact]
    public async Task HandleAsync_ZeroWeight_ReturnsMinimumWeightErrorWithoutGeocodingOrSaving()
    {
        var geocoder = new RecordingAddressGeocoder();
        var store = new RecordingBookingStore();
        var handler = CreateHandler(geocoder, store);

        var result = await handler.HandleAsync(
            ValidCommand with { Items = [new BookingItemInput("Small", 0m)] },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Minimum weight per item is 0.1 kg.", result.Errors["items[0]"][0]);
        Assert.False(geocoder.Called);
        Assert.Null(store.Booking);
    }

    [Fact]
    public async Task HandleAsync_DateExactly48HoursAhead_IsAccepted()
    {
        var handler = CreateHandler();

        var result = await handler.HandleAsync(ValidCommand, CancellationToken.None);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task HandleAsync_DateLessThan48HoursAhead_IsRejected()
    {
        var store = new RecordingBookingStore();
        var handler = CreateHandler(store: store);

        var result = await handler.HandleAsync(
            ValidCommand with { PickupDate = new DateOnly(2026, 12, 8) },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "Pickups must be booked at least 48 hours ahead",
            result.Errors["pickupDate"][0]);
        Assert.Null(store.Booking);
    }

    [Fact]
    public async Task HandleAsync_MissingSlot_ReturnsRequiredSlotError()
    {
        var geocoder = new RecordingAddressGeocoder();
        var handler = CreateHandler(geocoder);

        var result = await handler.HandleAsync(ValidCommand with { Slot = null }, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Choose morning or afternoon", result.Errors["slot"][0]);
        Assert.False(geocoder.Called);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task HandleAsync_ItemCountOutsideLimit_IsRejected(int itemCount)
    {
        var items = Enumerable.Repeat(new BookingItemInput("Small", 1m), itemCount).ToArray();
        var handler = CreateHandler();

        var result = await handler.HandleAsync(ValidCommand with { Items = items }, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("A booking must include 1 to 20 items.", result.Errors["items"][0]);
    }

    [Theory]
    [InlineData(AddressLookupStatus.NotFound, "We couldn't find that address. Check it or choose a suggestion.")]
    [InlineData(AddressLookupStatus.OutsideServiceArea, "We currently only collect within Auckland.")]
    public async Task HandleAsync_AddressIsNotBookable_ReturnsClearErrorAndDoesNotSave(
        AddressLookupStatus lookupStatus,
        string expectedMessage)
    {
        var store = new RecordingBookingStore();
        var geocoder = new RecordingAddressGeocoder(lookupStatus);
        var handler = CreateHandler(geocoder, store);

        var result = await handler.HandleAsync(ValidCommand, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(expectedMessage, result.Errors["address"][0]);
        Assert.Null(store.Booking);
    }

    private static CreateBookingHandler CreateHandler(
        RecordingAddressGeocoder? geocoder = null,
        RecordingBookingStore? store = null) =>
        new(
            new BookingRules
            {
                BookingLeadHours = 48,
                MaxItemsPerBooking = 20,
                MinItemWeightKg = 0.1m,
                MaxItemWeightKg = 30m,
                ServiceArea = new ServiceAreaRules { City = "Auckland" },
                Slots =
                [
                    new BookingSlotRule { Name = "Morning", Start = "09:00", End = "13:00" },
                    new BookingSlotRule { Name = "Afternoon", Start = "13:00", End = "17:00" }
                ],
                SizePresets =
                [
                    new BookingSizePreset
                    {
                        Name = "Small",
                        MaxLengthCm = 30,
                        MaxWidthCm = 20,
                        MaxHeightCm = 15
                    }
                ]
            },
            geocoder ?? new RecordingAddressGeocoder(),
            store ?? new RecordingBookingStore(),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero)));

    private static CreateBookingCommand ValidCommand =>
        new(
            "customer-1",
            "12 Queen Street, Auckland",
            "Call on arrival",
            new DateOnly(2026, 12, 9),
            "Morning",
            "+64210000000",
            [new BookingItemInput("Small", 30m)]);

    private sealed class RecordingAddressGeocoder(
        AddressLookupStatus status = AddressLookupStatus.Found) : IAddressGeocoder
    {
        public bool Called { get; private set; }

        public Task<AddressLookupResult> LocateAsync(
            string address,
            string serviceArea,
            CancellationToken cancellationToken)
        {
            Called = true;
            var location = status == AddressLookupStatus.Found
                ? new GeocodedAddress("Auckland Central", "Auckland", "NZ", -36.8485, 174.7633)
                : null;
            return Task.FromResult(new AddressLookupResult(status, location));
        }

        public Task<IReadOnlyList<AddressSuggestion>> SuggestAsync(
            string query,
            string serviceArea,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AddressSuggestion>>([]);
    }

    private sealed class RecordingBookingStore : IBookingStore
    {
        public Booking? Booking { get; private set; }

        public Task SaveAsync(Booking booking, CancellationToken cancellationToken)
        {
            Booking = booking;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
