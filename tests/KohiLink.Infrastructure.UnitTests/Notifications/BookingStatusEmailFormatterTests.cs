using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Infrastructure.Notifications;

namespace KohiLink.Infrastructure.UnitTests.Notifications;

public sealed class BookingStatusEmailFormatterTests
{
    [Fact]
    public void Format_FailedBooking_IncludesFailureReasonAndRescheduleLink()
    {
        var booking = CreateBooking();
        booking.ChangeStatus(BookingStatus.Scheduled);
        booking.ChangeStatus(BookingStatus.Assigned);
        booking.ChangeStatus(BookingStatus.EnRoute);
        booking.MarkFailed(PickupFailureReason.CustomerNotAvailable, null);

        var email = BookingStatusEmailFormatter.Format(
            booking,
            "customer@example.com",
            null,
            CreateRules(),
            "https://kohi.example");

        Assert.Contains("KL-EMAIL001", email.TextBody);
        Assert.Contains("Failed", email.TextBody);
        Assert.Contains("Customer not available", email.TextBody);
        Assert.Contains("Reschedule this pickup: https://kohi.example/", email.TextBody);
        Assert.Contains("href=\"https://kohi.example/\"", email.HtmlBody);
    }

    [Fact]
    public void Format_AssignedBookingWithPlannedArrival_IncludesBookedSlotAndClippedEtaWindow()
    {
        var booking = CreateBooking();
        booking.ChangeStatus(BookingStatus.Scheduled);
        booking.ChangeStatus(BookingStatus.Assigned);

        var email = BookingStatusEmailFormatter.Format(
            booking,
            "customer@example.com",
            new DateTimeOffset(2026, 12, 14, 20, 0, 0, TimeSpan.Zero),
            CreateRules(),
            null);

        Assert.Contains("Booked slot: Morning (09:00 to 13:00).", email.TextBody);
        Assert.Contains(
            "ETA window: 9:00 AM to 9:30 AM on 15 December (Auckland time).",
            email.TextBody);
    }

    private static Booking CreateBooking() =>
        new(
            "KL-EMAIL001",
            "customer-1",
            "12 Queen Street, Auckland",
            null,
            "Auckland Central",
            -36.8485,
            174.7633,
            new DateOnly(2026, 12, 15),
            "Morning",
            "+64210000000",
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            [new BookingItem("Small", 1m, 30, 20, 10)]);

    private static BookingRules CreateRules() =>
        new()
        {
            Eta = new EtaWindowRule { WindowMinutes = 30 },
            Slots =
            [
                new BookingSlotRule { Name = "Morning", Start = "09:00", End = "13:00" },
                new BookingSlotRule { Name = "Afternoon", Start = "13:00", End = "17:00" }
            ]
        };
}
