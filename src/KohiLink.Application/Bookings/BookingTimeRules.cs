namespace KohiLink.Application.Bookings;

public static class BookingTimeRules
{
    private static readonly TimeZoneInfo AucklandTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

    public static DateTimeOffset GetLeadTimeCutoffUtc(DateOnly pickupDate, int leadHours)
    {
        var pickupStartLocal = pickupDate.ToDateTime(
            new TimeOnly(9, 0),
            DateTimeKind.Unspecified);
        var pickupStartUtc = TimeZoneInfo.ConvertTimeToUtc(
            pickupStartLocal,
            AucklandTimeZone);
        return new DateTimeOffset(pickupStartUtc, TimeSpan.Zero).AddHours(-leadHours);
    }

    public static bool IsWithinLeadTime(
        DateOnly pickupDate,
        DateTimeOffset now,
        int leadHours) =>
        now <= GetLeadTimeCutoffUtc(pickupDate, leadHours);
}
