namespace KohiLink.Domain.Bookings;

public sealed class BookingItem
{
    public Guid Id { get; private set; }
    public Guid BookingId { get; private set; }
    public string SizePreset { get; private set; }
    public decimal WeightKg { get; private set; }
    public int LengthCm { get; private set; }
    public int WidthCm { get; private set; }
    public int HeightCm { get; private set; }

    private BookingItem()
    {
        SizePreset = string.Empty;
    }

    public BookingItem(string sizePreset, decimal weightKg, int lengthCm, int widthCm, int heightCm)
        : this()
    {
        Id = Guid.NewGuid();
        SizePreset = sizePreset;
        WeightKg = weightKg;
        LengthCm = lengthCm;
        WidthCm = widthCm;
        HeightCm = heightCm;
    }
}
