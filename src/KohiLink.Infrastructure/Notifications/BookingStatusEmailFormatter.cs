using System.Globalization;
using System.Net;
using System.Text;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;

namespace KohiLink.Infrastructure.Notifications;

public static class BookingStatusEmailFormatter
{
    private static readonly CultureInfo EmailCulture = CultureInfo.GetCultureInfo("en-NZ");
    private static readonly TimeZoneInfo AucklandTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

    public static BookingStatusEmail Format(
        Booking booking,
        string recipientEmail,
        DateTimeOffset? plannedArrivalAt,
        BookingRules rules,
        string? frontendBaseUrl)
    {
        var status = BookingStatusNames.Format(booking.Status);
        var textLines = new List<string>
        {
            $"Your pickup booking {booking.Reference} is now {status}."
        };
        if (booking.Status == BookingStatus.Assigned)
        {
            textLines.Add($"Booked slot: {FormatSlot(booking.Slot, rules)}.");
            var etaWindow = FormatEtaWindow(
                booking.PickupDate,
                booking.Slot,
                plannedArrivalAt,
                rules);
            if (etaWindow is not null)
            {
                textLines.Add($"ETA window: {etaWindow}.");
            }
        }

        if (booking.Status == BookingStatus.Failed)
        {
            var failureReason = booking.FailureReason is { } reason
                ? PickupFailureReasonNames.Format(reason)
                : "Pickup unsuccessful";
            textLines.Add($"Failure reason: {failureReason}.");
            if (!string.IsNullOrWhiteSpace(booking.FailureNote))
            {
                textLines.Add($"Additional details: {booking.FailureNote}");
            }

            var rescheduleUrl = GetRescheduleUrl(frontendBaseUrl);
            textLines.Add($"Reschedule this pickup: {rescheduleUrl}");
        }

        var textBody = string.Join(Environment.NewLine + Environment.NewLine, textLines);
        var htmlBody = FormatHtml(booking, status, textLines, frontendBaseUrl);
        return new BookingStatusEmail(
            recipientEmail,
            $"KohiLink pickup {booking.Reference}: {status}",
            htmlBody,
            textBody);
    }

    private static string FormatHtml(
        Booking booking,
        string status,
        IReadOnlyList<string> textLines,
        string? frontendBaseUrl)
    {
        var html = new StringBuilder()
            .Append("<p>Your pickup booking ")
            .Append(WebUtility.HtmlEncode(booking.Reference))
            .Append(" is now ")
            .Append(WebUtility.HtmlEncode(status))
            .Append(".</p>");

        foreach (var line in textLines.Skip(1))
        {
            if (booking.Status == BookingStatus.Failed
                && line.StartsWith("Reschedule this pickup:", StringComparison.Ordinal))
            {
                var rescheduleUrl = GetRescheduleUrl(frontendBaseUrl);
                html.Append("<p><a href=\"")
                    .Append(WebUtility.HtmlEncode(rescheduleUrl))
                    .Append("\">Reschedule this pickup</a></p>");
            }
            else
            {
                html.Append("<p>").Append(WebUtility.HtmlEncode(line)).Append("</p>");
            }
        }

        return html.ToString();
    }

    private static string FormatSlot(string slotName, BookingRules rules)
    {
        var slot = rules.Slots.SingleOrDefault(candidate =>
            string.Equals(candidate.Name, slotName, StringComparison.OrdinalIgnoreCase));
        return slot is null
            ? slotName
            : $"{slot.Name} ({slot.Start} to {slot.End})";
    }

    private static string? FormatEtaWindow(
        DateOnly pickupDate,
        string slotName,
        DateTimeOffset? plannedArrivalAt,
        BookingRules rules)
    {
        if (!plannedArrivalAt.HasValue)
        {
            return null;
        }

        if (rules.Eta.WindowMinutes < 1)
        {
            throw new InvalidOperationException("The ETA window must be at least one minute.");
        }

        var slot = rules.Slots.SingleOrDefault(candidate =>
            string.Equals(candidate.Name, slotName, StringComparison.OrdinalIgnoreCase));
        if (slot is null)
        {
            return null;
        }

        var arrival = TimeZoneInfo.ConvertTime(plannedArrivalAt.Value, AucklandTimeZone).DateTime;
        var slotStart = pickupDate.ToDateTime(
            TimeOnly.Parse(slot.Start, CultureInfo.InvariantCulture));
        var slotEnd = pickupDate.ToDateTime(
            TimeOnly.Parse(slot.End, CultureInfo.InvariantCulture));
        var etaStart = Max(arrival.AddMinutes(-rules.Eta.WindowMinutes), slotStart);
        var etaEnd = Min(arrival.AddMinutes(rules.Eta.WindowMinutes), slotEnd);
        if (etaStart > etaEnd)
        {
            throw new InvalidOperationException("The planned arrival is outside the booked slot.");
        }

        return $"{etaStart.ToString("h:mm tt", CultureInfo.InvariantCulture)} to "
            + $"{etaEnd.ToString("h:mm tt", CultureInfo.InvariantCulture)} on "
            + $"{pickupDate.ToString("d MMMM", EmailCulture)} (Auckland time)";
    }

    private static string GetRescheduleUrl(string? frontendBaseUrl)
    {
        if (!Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var baseUri)
            || baseUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "EmailNotifications:FrontendBaseUrl must be an absolute HTTP or HTTPS URL.");
        }

        return new Uri(baseUri, "/").ToString();
    }

    private static DateTime Max(DateTime first, DateTime second) =>
        first >= second ? first : second;

    private static DateTime Min(DateTime first, DateTime second) =>
        first <= second ? first : second;
}
