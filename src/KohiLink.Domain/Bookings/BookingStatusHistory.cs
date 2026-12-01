namespace KohiLink.Domain.Bookings;

public sealed class BookingStatusHistory
{
    public Guid Id { get; private set; }
    public Guid BookingId { get; private set; }
    public BookingStatus FromStatus { get; private set; }
    public BookingStatus ToStatus { get; private set; }
    public string ChangedById { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
    public string? Note { get; private set; }

    private BookingStatusHistory()
    {
        ChangedById = string.Empty;
    }

    public BookingStatusHistory(
        Guid bookingId,
        BookingStatus fromStatus,
        BookingStatus toStatus,
        string changedById,
        DateTimeOffset changedAt,
        string? note = null)
        : this()
    {
        Id = Guid.NewGuid();
        BookingId = bookingId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ChangedById = changedById;
        ChangedAt = changedAt;
        Note = note;
    }
}
