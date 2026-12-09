using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

public sealed class BookingRules
{
    public int BookingLeadHours { get; set; }
    public int MaxItemsPerBooking { get; set; }
    public decimal MinItemWeightKg { get; set; }
    public decimal MaxItemWeightKg { get; set; }
    public CollectionHoursRule CollectionHours { get; set; } = new();
    public EtaWindowRule Eta { get; set; } = new();
    public ServiceAreaRules ServiceArea { get; set; } = new();
    public List<BookingSlotRule> Slots { get; set; } = [];
    public List<BookingSizePreset> SizePresets { get; set; } = [];
}

public sealed class EtaWindowRule
{
    public int WindowMinutes { get; set; } = 30;
}

public sealed class CollectionHoursRule
{
    public string Start { get; set; } = "09:00";
    public string End { get; set; } = "17:00";
}

public sealed class ServiceAreaRules
{
    public string City { get; set; } = string.Empty;
}

public sealed class BookingSlotRule
{
    public string Name { get; set; } = string.Empty;
    public string Start { get; set; } = string.Empty;
    public string End { get; set; } = string.Empty;
}

public sealed class BookingSizePreset
{
    public string Name { get; set; } = string.Empty;
    public int MaxLengthCm { get; set; }
    public int MaxWidthCm { get; set; }
    public int MaxHeightCm { get; set; }
}

public sealed record BookingItemInput(string? SizePreset, decimal WeightKg);

public sealed record CreateBookingCommand(
    string CustomerId,
    string? Address,
    string? AccessNotes,
    DateOnly PickupDate,
    string? Slot,
    string? ContactNumber,
    IReadOnlyList<BookingItemInput>? Items);

public sealed record GeocodedAddress(
    string Suburb,
    string Region,
    string Country,
    double Latitude,
    double Longitude);

public sealed record AddressSuggestion(string Label);

public enum AddressLookupStatus
{
    Found,
    NotFound,
    OutsideServiceArea
}

public sealed record AddressLookupResult(AddressLookupStatus Status, GeocodedAddress? Address = null);

public interface IAddressGeocoder
{
    Task<AddressLookupResult> LocateAsync(string address, string serviceArea, CancellationToken cancellationToken);
    Task<IReadOnlyList<AddressSuggestion>> SuggestAsync(
        string query,
        string serviceArea,
        CancellationToken cancellationToken);
}

public interface IBookingStore
{
    Task SaveAsync(Booking booking, CancellationToken cancellationToken);
}

public sealed record CreateBookingResult(
    bool Succeeded,
    string? Reference,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static CreateBookingResult Success(string reference) =>
        new(true, reference, new Dictionary<string, string[]>());

    public static CreateBookingResult Failure(IReadOnlyDictionary<string, string[]> errors) =>
        new(false, null, errors);
}

public sealed class GeocodingUnavailableException : Exception
{
    public GeocodingUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class CreateBookingHandler(
    BookingRules rules,
    IAddressGeocoder geocoder,
    IBookingStore bookingStore,
    TimeProvider timeProvider)
{
    public async Task<CreateBookingResult> HandleAsync(
        CreateBookingCommand command,
        CancellationToken cancellationToken)
    {
        var errors = Validate(command);
        if (errors.Count > 0)
        {
            return CreateBookingResult.Failure(errors);
        }

        var address = command.Address!.Trim();
        var lookup = await geocoder.LocateAsync(
            address,
            rules.ServiceArea.City,
            cancellationToken);

        if (lookup.Status == AddressLookupStatus.NotFound)
        {
            return Failure("address", "We couldn't find that address. Check it or choose a suggestion.");
        }

        if (lookup.Status == AddressLookupStatus.OutsideServiceArea)
        {
            return Failure("address", "We currently only collect within Auckland.");
        }

        var locatedAddress = lookup.Address
            ?? throw new InvalidOperationException("The geocoder returned a location without address details.");
        var now = timeProvider.GetUtcNow();
        var items = command.Items!.Select(item =>
        {
            var preset = rules.SizePresets.Single(size =>
                string.Equals(size.Name, item.SizePreset, StringComparison.OrdinalIgnoreCase));
            return new BookingItem(
                preset.Name,
                item.WeightKg,
                preset.MaxLengthCm,
                preset.MaxWidthCm,
                preset.MaxHeightCm);
        });
        var reference = $"KL-{Guid.NewGuid():N}"[..11].ToUpperInvariant();
        var booking = new Booking(
            reference,
            command.CustomerId,
            address,
            string.IsNullOrWhiteSpace(command.AccessNotes) ? null : command.AccessNotes.Trim(),
            locatedAddress.Suburb,
            locatedAddress.Latitude,
            locatedAddress.Longitude,
            command.PickupDate,
            rules.Slots.Single(slot =>
                string.Equals(slot.Name, command.Slot, StringComparison.OrdinalIgnoreCase)).Name,
            command.ContactNumber!.Trim(),
            now,
            items);

        await bookingStore.SaveAsync(booking, cancellationToken);
        return CreateBookingResult.Success(reference);
    }

    private Dictionary<string, string[]> Validate(CreateBookingCommand command)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(command.CustomerId))
        {
            errors["customer"] = ["A customer account is required."];
        }

        if (string.IsNullOrWhiteSpace(command.Address))
        {
            errors["address"] = ["Enter a pickup address."];
        }
        else if (command.Address.Trim().Length > 500)
        {
            errors["address"] = ["Pickup address must be no more than 500 characters."];
        }

        if (command.AccessNotes?.Length > 1000)
        {
            errors["accessNotes"] = ["Access notes must be no more than 1000 characters."];
        }

        if (string.IsNullOrWhiteSpace(command.ContactNumber))
        {
            errors["contactNumber"] = ["Enter a contact number."];
        }
        else if (command.ContactNumber.Trim().Length > 50)
        {
            errors["contactNumber"] = ["Contact number must be no more than 50 characters."];
        }

        if (string.IsNullOrWhiteSpace(command.Slot)
            || !rules.Slots.Any(slot =>
                string.Equals(slot.Name, command.Slot, StringComparison.OrdinalIgnoreCase)))
        {
            errors["slot"] = ["Choose morning or afternoon"];
        }

        if (IsTooSoon(command.PickupDate))
        {
            errors["pickupDate"] = ["Pickups must be booked at least 48 hours ahead"];
        }

        var items = command.Items ?? [];
        if (items.Count is < 1 || items.Count > rules.MaxItemsPerBooking)
        {
            errors["items"] = [$"A booking must include 1 to {rules.MaxItemsPerBooking} items."];
        }
        else
        {
            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                var itemErrors = new List<string>();
                if (!rules.SizePresets.Any(size =>
                    string.Equals(size.Name, item.SizePreset, StringComparison.OrdinalIgnoreCase)))
                {
                    itemErrors.Add("Choose a valid size preset.");
                }

                if (item.WeightKg > rules.MaxItemWeightKg)
                {
                    itemErrors.Add($"Maximum weight per item is {rules.MaxItemWeightKg} kg");
                }
                else if (item.WeightKg < rules.MinItemWeightKg)
                {
                    itemErrors.Add($"Minimum weight per item is {rules.MinItemWeightKg} kg.");
                }

                if (itemErrors.Count > 0)
                {
                    errors[$"items[{index}]"] = [.. itemErrors];
                }
            }
        }

        return errors;
    }

    private bool IsTooSoon(DateOnly pickupDate) =>
        !BookingTimeRules.IsWithinLeadTime(
            pickupDate,
            timeProvider.GetUtcNow(),
            rules.BookingLeadHours);

    private static CreateBookingResult Failure(string field, string message) =>
        CreateBookingResult.Failure(new Dictionary<string, string[]> { [field] = [message] });
}
