namespace KohiLink.Domain.Bookings;

public sealed class Booking
{
    private readonly List<BookingItem> _items;

    public Guid Id { get; private set; }
    public string Reference { get; private set; }
    public string CustomerId { get; private set; }
    public string Address { get; private set; }
    public string? AccessNotes { get; private set; }
    public string Suburb { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public DateOnly PickupDate { get; private set; }
    public string Slot { get; private set; }
    public string ContactNumber { get; private set; }
    public BookingStatus Status { get; private set; }
    public long RowVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyCollection<BookingItem> Items => _items;

    private Booking()
    {
        Reference = string.Empty;
        CustomerId = string.Empty;
        Address = string.Empty;
        Suburb = string.Empty;
        Slot = string.Empty;
        ContactNumber = string.Empty;
        _items = [];
    }

    public Booking(
        string reference,
        string customerId,
        string address,
        string? accessNotes,
        string suburb,
        double latitude,
        double longitude,
        DateOnly pickupDate,
        string slot,
        string contactNumber,
        DateTimeOffset createdAt,
        IEnumerable<BookingItem> items)
        : this()
    {
        Id = Guid.NewGuid();
        Reference = reference;
        CustomerId = customerId;
        Address = address;
        AccessNotes = accessNotes;
        Suburb = suburb;
        Latitude = latitude;
        Longitude = longitude;
        PickupDate = pickupDate;
        Slot = slot;
        ContactNumber = contactNumber;
        Status = BookingStatus.Requested;
        CreatedAt = createdAt;
        _items.AddRange(items);
    }

    public void ChangeStatus(BookingStatus newStatus)
    {
        if (!StatusTransitions.IsAllowed(Status, newStatus))
        {
            throw new InvalidOperationException(
                $"A booking cannot transition from {Status} to {newStatus}.");
        }

        Status = newStatus;
        RowVersion = checked(RowVersion + 1);
    }
}
