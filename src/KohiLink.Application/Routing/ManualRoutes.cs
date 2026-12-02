using System.Globalization;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
using KohiLink.Domain.Fleet;
using KohiLink.Domain.Routing;

namespace KohiLink.Application.Routing;

public sealed record ManualPickupOption(
    Guid Id,
    string Reference,
    DateOnly PickupDate,
    string Slot,
    string Suburb,
    decimal WeightKg,
    decimal VolumeM3);

public sealed record ManualRouteDriverOption(
    string DriverId,
    string DriverName,
    Guid VehicleId,
    string VehicleRegistration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3);

/// <summary>One pickup stop and its route-planning and execution details.</summary>
public sealed record ManualRouteStop(
    Guid BookingId,
    string Reference,
    string Address,
    string? AccessNotes,
    string Suburb,
    string Slot,
    string Status,
    int SequenceNumber,
    double Latitude,
    double Longitude,
    DateTimeOffset? ArrivedAt,
    DateTimeOffset? PlannedArrivalAt,
    int? WaitingTimeSeconds,
    string? FailureReason,
    string? FailureNote,
    IReadOnlyList<ManualRouteItem> Items);

public sealed record ManualRouteItem(string SizePreset, decimal WeightKg);

/// <summary>A coordinator or driver view of a route and its ordered stops.</summary>
public sealed record ManualRouteView(
    Guid Id,
    string DriverId,
    string DriverName,
    DateOnly PickupDate,
    Guid VehicleId,
    string VehicleRegistration,
    string Status,
    DateTimeOffset? PlannedDepartureAt,
    int? TotalTravelTimeSeconds,
    int? TotalWaitingTimeSeconds,
    IReadOnlyList<ManualRouteStop> Stops,
    decimal TotalWeightKg = 0m,
    decimal TotalVolumeM3 = 0m,
    decimal MaxLoadKg = 0m,
    decimal CargoVolumeM3 = 0m);

public sealed record ManualRouteAssignmentData(
    DriverShift? Shift,
    Vehicle? Vehicle,
    Route? ExistingRoute,
    IReadOnlyList<Booking> SelectedBookings,
    IReadOnlyList<Booking> ExistingBookings);

public sealed record RouteApprovalData(
    Route Route,
    Vehicle Vehicle,
    IReadOnlyList<Booking> Pickups);

public sealed record DriverStopUpdateData(RouteStop Stop, Booking Booking);

public static class PickupMetrics
{
    public static decimal GetVolumeM3(Booking booking) =>
        booking.Items.Sum(item =>
            (decimal)item.LengthCm * item.WidthCm * item.HeightCm / 1_000_000m);
}

public interface IManualRouteStore
{
    Task<IReadOnlyList<Booking>> ListScheduledPickupsAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ManualRouteDriverOption>> ListWorkingDriversAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ManualRouteView>> ListRoutesForDateAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken);

    Task<ManualRouteView?> GetDriverRouteAsync(
        string driverId,
        DateOnly pickupDate,
        CancellationToken cancellationToken);

    Task<ManualRouteAssignmentData> GetAssignmentDataAsync(
        string driverId,
        DateOnly pickupDate,
        IReadOnlyCollection<Guid> bookingIds,
        CancellationToken cancellationToken);

    Task<Route?> FindRouteForUpdateAsync(Guid routeId, CancellationToken cancellationToken);

    Task SaveAssignmentAsync(
        Route route,
        IReadOnlyList<BookingStatusHistory> history,
        CancellationToken cancellationToken);

    Task SaveRouteAsync(Route route, CancellationToken cancellationToken);

    Task<RouteApprovalData?> GetRouteApprovalDataAsync(
        Guid routeId,
        CancellationToken cancellationToken);

    Task SaveApprovedRouteAsync(
        Route route,
        IReadOnlyList<BookingStatusHistory> history,
        CancellationToken cancellationToken);

    Task<DriverStopUpdateData?> GetDriverStopForUpdateAsync(
        string driverId,
        DateOnly pickupDate,
        Guid bookingId,
        CancellationToken cancellationToken);

    Task SaveDriverStopAsync(
        DriverStopUpdateData data,
        BookingStatusHistory? history,
        CancellationToken cancellationToken);
}

public sealed record ListManualPickupsQuery(DateOnly PickupDate);

public sealed class ListManualPickupsHandler(IManualRouteStore store)
{
    public async Task<IReadOnlyList<ManualPickupOption>> HandleAsync(
        ListManualPickupsQuery query,
        CancellationToken cancellationToken)
    {
        var bookings = await store.ListScheduledPickupsAsync(query.PickupDate, cancellationToken);
        return bookings.Select(booking => new ManualPickupOption(
            booking.Id,
            booking.Reference,
            booking.PickupDate,
            booking.Slot,
            booking.Suburb,
            booking.Items.Sum(item => item.WeightKg),
            PickupMetrics.GetVolumeM3(booking))).ToArray();
    }
}

public sealed class ListManualRouteDriversHandler(IManualRouteStore store)
{
    public Task<IReadOnlyList<ManualRouteDriverOption>> HandleAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        store.ListWorkingDriversAsync(pickupDate, cancellationToken);
}

public sealed class ListCoordinatorRoutesHandler(IManualRouteStore store)
{
    public Task<IReadOnlyList<ManualRouteView>> HandleAsync(
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        store.ListRoutesForDateAsync(pickupDate, cancellationToken);
}

public sealed class GetDriverRouteHandler(IManualRouteStore store)
{
    public Task<ManualRouteView?> HandleAsync(
        string driverId,
        DateOnly pickupDate,
        CancellationToken cancellationToken) =>
        store.GetDriverRouteAsync(driverId, pickupDate, cancellationToken);
}

public sealed record AssignManualRouteCommand(
    string DriverId,
    DateOnly PickupDate,
    IReadOnlyList<Guid>? BookingIds,
    string CoordinatorId);

public enum AssignManualRouteStatus
{
    Assigned,
    Conflict,
    InvalidPickups,
    OverCapacity
}

public sealed record AssignManualRouteResult(
    AssignManualRouteStatus Status,
    Guid? RouteId = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);

public sealed class AssignManualRouteHandler(
    IManualRouteStore store,
    IBookingStatusNotificationService notifications,
    TimeProvider timeProvider)
{
    public async Task<AssignManualRouteResult> HandleAsync(
        AssignManualRouteCommand command,
        CancellationToken cancellationToken)
    {
        var bookingIds = command.BookingIds;
        if (string.IsNullOrWhiteSpace(command.DriverId)
            || string.IsNullOrWhiteSpace(command.CoordinatorId)
            || bookingIds is null
            || bookingIds.Count == 0
            || bookingIds.Any(id => id == Guid.Empty)
            || bookingIds.Distinct().Count() != bookingIds.Count)
        {
            return Failure(
                AssignManualRouteStatus.InvalidPickups,
                "bookingIds",
                "Choose one or more distinct scheduled pickups.");
        }

        var data = await store.GetAssignmentDataAsync(
            command.DriverId,
            command.PickupDate,
            bookingIds,
            cancellationToken);
        if (data.Shift is null || data.Vehicle is null)
        {
            return Failure(
                AssignManualRouteStatus.Conflict,
                "driverId",
                "The selected driver is not working on the pickup date with an available vehicle.");
        }

        if (data.SelectedBookings.Count != bookingIds.Count
            || data.SelectedBookings.Any(booking =>
                booking.PickupDate != command.PickupDate
                || booking.Status != BookingStatus.Scheduled))
        {
            return Failure(
                AssignManualRouteStatus.InvalidPickups,
                "bookingIds",
                "Only Scheduled pickups for the selected date can be assigned.");
        }

        if (data.ExistingRoute is not null
            && data.ExistingRoute.Status != RouteStatus.Approved)
        {
            return Failure(
                AssignManualRouteStatus.Conflict,
                "driverId",
                "The driver already has a route awaiting approval for this date.");
        }

        if (data.ExistingRoute is not null
            && data.ExistingRoute.VehicleId != data.Vehicle.Id)
        {
            return Failure(
                AssignManualRouteStatus.Conflict,
                "driverId",
                "The driver's shift vehicle does not match the vehicle on the assigned route.");
        }

        var allRouteBookings = data.ExistingBookings.Concat(data.SelectedBookings).ToArray();
        var totalWeightKg = allRouteBookings.Sum(booking =>
            booking.Items.Sum(item => item.WeightKg));
        var totalVolumeM3 = allRouteBookings.Sum(PickupMetrics.GetVolumeM3);
        var weightOverKg = Math.Max(0m, totalWeightKg - data.Vehicle.MaxLoadKg);
        var volumeOverM3 = Math.Max(0m, totalVolumeM3 - data.Vehicle.CargoVolumeM3);
        if (weightOverKg > 0 || volumeOverM3 > 0)
        {
            var message =
                $"Vehicle capacity exceeded by {weightOverKg.ToString("0.##", CultureInfo.InvariantCulture)} kg "
                + $"and {volumeOverM3.ToString("0.###", CultureInfo.InvariantCulture)} m³.";
            return Failure(AssignManualRouteStatus.OverCapacity, "bookingIds", message);
        }

        var assignedAt = timeProvider.GetUtcNow();
        var route = data.ExistingRoute ?? new Route(
            command.DriverId,
            command.PickupDate,
            data.Vehicle.Id,
            assignedAt);
        route.AddStops(bookingIds);

        var history = new List<BookingStatusHistory>(data.SelectedBookings.Count);
        foreach (var booking in data.SelectedBookings)
        {
            var previousStatus = booking.Status;
            booking.ChangeStatus(BookingStatus.Assigned);
            history.Add(new BookingStatusHistory(
                booking.Id,
                previousStatus,
                BookingStatus.Assigned,
                command.CoordinatorId,
                assignedAt));
        }

        await store.SaveAssignmentAsync(route, history, cancellationToken);
        foreach (var booking in data.SelectedBookings)
        {
            await notifications.NotifyAsync(booking, cancellationToken);
        }

        return new(AssignManualRouteStatus.Assigned, route.Id);
    }

    private static AssignManualRouteResult Failure(
        AssignManualRouteStatus status,
        string field,
        string message) =>
        new(status, Errors: new Dictionary<string, string[]> { [field] = [message] });
}

public sealed record ReorderManualRouteCommand(Guid RouteId, IReadOnlyList<Guid>? BookingIds);

public enum ReorderManualRouteStatus
{
    Saved,
    NotFound,
    InvalidOrder
}

public sealed class ReorderManualRouteHandler(IManualRouteStore store)
{
    public async Task<ReorderManualRouteStatus> HandleAsync(
        ReorderManualRouteCommand command,
        CancellationToken cancellationToken)
    {
        var bookingIds = command.BookingIds;
        if (bookingIds is null
            || bookingIds.Count == 0
            || bookingIds.Any(id => id == Guid.Empty)
            || bookingIds.Distinct().Count() != bookingIds.Count)
        {
            return ReorderManualRouteStatus.InvalidOrder;
        }

        var route = await store.FindRouteForUpdateAsync(command.RouteId, cancellationToken);
        if (route is null)
        {
            return ReorderManualRouteStatus.NotFound;
        }

        if (!route.SetStopOrder(bookingIds))
        {
            return ReorderManualRouteStatus.InvalidOrder;
        }

        await store.SaveRouteAsync(route, cancellationToken);
        return ReorderManualRouteStatus.Saved;
    }
}

public enum DriverStopAction
{
    Start,
    Arrive,
    Collect,
    Fail
}

public sealed record UpdateDriverStopCommand(
    string DriverId,
    DateOnly PickupDate,
    Guid BookingId,
    DriverStopAction Action,
    string? FailureReason = null,
    string? FailureNote = null);

public enum UpdateDriverStopStatus
{
    Succeeded,
    NotFound,
    InvalidTransition,
    MissingFailureReason,
    InvalidFailureReason,
    InvalidFailureNote
}

public sealed class UpdateDriverStopHandler(
    IManualRouteStore store,
    IBookingStatusNotificationService notifications,
    TimeProvider timeProvider)
{
    public async Task<UpdateDriverStopStatus> HandleAsync(
        UpdateDriverStopCommand command,
        CancellationToken cancellationToken)
    {
        var data = await store.GetDriverStopForUpdateAsync(
            command.DriverId,
            command.PickupDate,
            command.BookingId,
            cancellationToken);
        if (data is null)
        {
            return UpdateDriverStopStatus.NotFound;
        }

        var now = timeProvider.GetUtcNow();
        BookingStatusHistory? history = null;
        switch (command.Action)
        {
            case DriverStopAction.Start when data.Booking.Status == BookingStatus.EnRoute:
                return UpdateDriverStopStatus.Succeeded;
            case DriverStopAction.Start when data.Booking.Status == BookingStatus.Assigned:
                data.Booking.ChangeStatus(BookingStatus.EnRoute);
                history = CreateHistory(data.Booking, BookingStatus.Assigned, command.DriverId, now);
                break;
            case DriverStopAction.Arrive when data.Booking.Status == BookingStatus.EnRoute:
                if (data.Stop.ArrivedAt is null)
                {
                    data.Stop.RecordArrival(now);
                }
                else
                {
                    return UpdateDriverStopStatus.Succeeded;
                }

                break;
            case DriverStopAction.Collect when data.Booking.Status == BookingStatus.EnRoute:
                data.Booking.ChangeStatus(BookingStatus.Collected);
                history = CreateHistory(data.Booking, BookingStatus.EnRoute, command.DriverId, now);
                break;
            case DriverStopAction.Collect when data.Booking.Status == BookingStatus.Collected:
                return UpdateDriverStopStatus.Succeeded;
            case DriverStopAction.Fail when data.Booking.Status == BookingStatus.EnRoute:
                if (string.IsNullOrWhiteSpace(command.FailureReason))
                {
                    return UpdateDriverStopStatus.MissingFailureReason;
                }

                if (!PickupFailureReasonNames.TryParse(command.FailureReason, out var failureReason))
                {
                    return UpdateDriverStopStatus.InvalidFailureReason;
                }

                if (command.FailureNote?.Length > 200
                    || (failureReason == PickupFailureReason.Other
                        && string.IsNullOrWhiteSpace(command.FailureNote)))
                {
                    return UpdateDriverStopStatus.InvalidFailureNote;
                }

                data.Booking.MarkFailed(failureReason, command.FailureNote);
                history = CreateHistory(data.Booking, BookingStatus.EnRoute, command.DriverId, now);
                break;
            case DriverStopAction.Fail when data.Booking.Status == BookingStatus.Failed:
                return UpdateDriverStopStatus.Succeeded;
            case DriverStopAction.Start or DriverStopAction.Arrive
                or DriverStopAction.Collect or DriverStopAction.Fail:
                return UpdateDriverStopStatus.InvalidTransition;
            default:
                throw new InvalidOperationException("Unknown driver stop action.");
        }

        await store.SaveDriverStopAsync(data, history, cancellationToken);
        if (history is not null)
        {
            await notifications.NotifyAsync(data.Booking, cancellationToken);
        }

        return UpdateDriverStopStatus.Succeeded;
    }

    private static BookingStatusHistory CreateHistory(
        Booking booking,
        BookingStatus previousStatus,
        string driverId,
        DateTimeOffset changedAt) =>
        new(booking.Id, previousStatus, booking.Status, driverId, changedAt);
}
