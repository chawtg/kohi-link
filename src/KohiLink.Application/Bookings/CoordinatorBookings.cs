using KohiLink.Domain.Bookings;

namespace KohiLink.Application.Bookings;

public interface ICoordinatorBookingStore
{
    Task<IReadOnlyList<Booking>> ListAsync(
        BookingStatus? status,
        DateOnly? pickupDate,
        string? suburb,
        CancellationToken cancellationToken);

    Task<Booking?> FindByIdAsync(Guid bookingId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CoordinatorBookingStatusHistoryEntry>?> GetStatusHistoryAsync(
        Guid bookingId,
        CancellationToken cancellationToken);

    Task SaveStatusChangeAsync(
        Booking booking,
        BookingStatusHistory history,
        CancellationToken cancellationToken);
}

public sealed class BookingConcurrencyException : Exception
{
    public BookingConcurrencyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed record CoordinatorBookingListItem(
    Guid Id,
    string Reference,
    string Suburb,
    DateOnly PickupDate,
    string Slot,
    string Status,
    string? FailureReason);

public sealed record CoordinatorBookingItem(
    string SizePreset,
    decimal WeightKg);

public sealed record CoordinatorBookingDetails(
    Guid Id,
    string Reference,
    string Address,
    string? AccessNotes,
    string Suburb,
    DateOnly PickupDate,
    string Slot,
    string ContactNumber,
    string Status,
    string? FailureReason,
    string? FailureNote,
    IReadOnlyList<CoordinatorBookingItem> Items);

public sealed record CoordinatorBookingStatusHistoryEntry(
    Guid Id,
    string FromStatus,
    string ToStatus,
    string ChangedBy,
    DateTimeOffset ChangedAt,
    string? Note);

public sealed record ListCoordinatorBookingsQuery(
    string? Status,
    DateOnly? PickupDate,
    string? Area);

public sealed record ListCoordinatorBookingsResult(
    bool Succeeded,
    IReadOnlyList<CoordinatorBookingListItem> Bookings,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static ListCoordinatorBookingsResult Success(
        IReadOnlyList<CoordinatorBookingListItem> bookings) =>
        new(true, bookings, new Dictionary<string, string[]>());

    public static ListCoordinatorBookingsResult Failure(string field, string message) =>
        new(false, [], new Dictionary<string, string[]> { [field] = [message] });
}

public static class BookingStatusNames
{
    public static string Format(BookingStatus status) =>
        status == BookingStatus.EnRoute ? "En route" : status.ToString();

    public static bool TryParse(string value, out BookingStatus status)
    {
        var normalized = value.Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
        return Enum.TryParse(normalized, ignoreCase: true, out status)
            && Enum.IsDefined(status);
    }
}

public static class PickupFailureReasonNames
{
    public static string Format(PickupFailureReason reason) =>
        reason switch
        {
            PickupFailureReason.CustomerNotAvailable => "Customer not available",
            PickupFailureReason.ItemsNotReady => "Items not ready",
            PickupFailureReason.WrongOrInaccessibleAddress => "Wrong or inaccessible address",
            PickupFailureReason.AccessProblem => "Access problem",
            PickupFailureReason.Other => "Other",
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };

    public static bool TryParse(string? value, out PickupFailureReason reason)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            var normalized = value.Trim();
            if (Enum.TryParse(normalized, ignoreCase: true, out reason)
                && Enum.IsDefined(reason)
                && string.Equals(reason.ToString(), normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (var candidate in Enum.GetValues<PickupFailureReason>())
            {
                if (string.Equals(Format(candidate), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    reason = candidate;
                    return true;
                }
            }
        }

        reason = default;
        return false;
    }
}

public sealed class ListCoordinatorBookingsHandler(ICoordinatorBookingStore store)
{
    public async Task<ListCoordinatorBookingsResult> HandleAsync(
        ListCoordinatorBookingsQuery query,
        CancellationToken cancellationToken)
    {
        BookingStatus? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!BookingStatusNames.TryParse(query.Status, out var parsedStatus))
            {
                return ListCoordinatorBookingsResult.Failure(
                    "status",
                    "Choose a valid booking status.");
            }

            status = parsedStatus;
        }

        var bookings = await store.ListAsync(
            status,
            query.PickupDate,
            string.IsNullOrWhiteSpace(query.Area) ? null : query.Area.Trim(),
            cancellationToken);

        return ListCoordinatorBookingsResult.Success(bookings
            .Select(booking => new CoordinatorBookingListItem(
                booking.Id,
                booking.Reference,
                booking.Suburb,
                booking.PickupDate,
                booking.Slot,
                BookingStatusNames.Format(booking.Status),
                booking.FailureReason is { } reason
                    ? PickupFailureReasonNames.Format(reason)
                    : null))
            .ToArray());
    }
}

public sealed class GetCoordinatorBookingHandler(ICoordinatorBookingStore store)
{
    public async Task<CoordinatorBookingDetails?> HandleAsync(
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var booking = await store.FindByIdAsync(bookingId, cancellationToken);
        return booking is null
            ? null
            : new CoordinatorBookingDetails(
                booking.Id,
                booking.Reference,
                booking.Address,
                booking.AccessNotes,
                booking.Suburb,
                booking.PickupDate,
                booking.Slot,
                booking.ContactNumber,
                BookingStatusNames.Format(booking.Status),
                booking.FailureReason is { } reason
                    ? PickupFailureReasonNames.Format(reason)
                    : null,
                booking.FailureNote,
                booking.Items
                    .Select(item => new CoordinatorBookingItem(item.SizePreset, item.WeightKg))
                    .ToArray());
    }
}

public sealed class GetCoordinatorBookingStatusHistoryHandler(ICoordinatorBookingStore store)
{
    public Task<IReadOnlyList<CoordinatorBookingStatusHistoryEntry>?> HandleAsync(
        Guid bookingId,
        CancellationToken cancellationToken) =>
        store.GetStatusHistoryAsync(bookingId, cancellationToken);
}

public sealed record AcceptCoordinatorBookingCommand(Guid BookingId, string CoordinatorId);

public enum AcceptCoordinatorBookingStatus
{
    Accepted,
    NotFound,
    InvalidStatus
}

public sealed class AcceptCoordinatorBookingHandler(
    ICoordinatorBookingStore store,
    IBookingStatusNotificationService notifications,
    TimeProvider timeProvider)
{
    public async Task<AcceptCoordinatorBookingStatus> HandleAsync(
        AcceptCoordinatorBookingCommand command,
        CancellationToken cancellationToken)
    {
        var booking = await store.FindByIdAsync(command.BookingId, cancellationToken);
        if (booking is null)
        {
            return AcceptCoordinatorBookingStatus.NotFound;
        }

        if (booking.Status == BookingStatus.Scheduled)
        {
            return AcceptCoordinatorBookingStatus.Accepted;
        }

        if (booking.Status is not (BookingStatus.Requested or BookingStatus.Rescheduled))
        {
            return AcceptCoordinatorBookingStatus.InvalidStatus;
        }

        var previousStatus = booking.Status;
        booking.ChangeStatus(BookingStatus.Scheduled);
        var history = new BookingStatusHistory(
            booking.Id,
            previousStatus,
            BookingStatus.Scheduled,
            command.CoordinatorId,
            timeProvider.GetUtcNow());

        await store.SaveStatusChangeAsync(booking, history, cancellationToken);
        await notifications.NotifyAsync(booking, cancellationToken);
        return AcceptCoordinatorBookingStatus.Accepted;
    }
}
