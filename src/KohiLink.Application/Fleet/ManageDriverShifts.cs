using System.Globalization;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Fleet;

namespace KohiLink.Application.Fleet;

public sealed record SetDriverShiftCommand(
    string DriverId,
    DateOnly ShiftDate,
    string? StartTime,
    string? EndTime,
    Guid VehicleId);

public sealed record DriverShiftSummary(
    string DriverId,
    string DriverName,
    DateOnly ShiftDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    Guid VehicleId,
    string VehicleRegistration);

public enum DriverShiftStoreStatus
{
    Saved,
    DriverNotFound,
    VehicleNotFound,
    VehicleUnavailable,
    VehicleAlreadyAssigned,
    DriverAlreadyHasShift
}

public sealed record DriverShiftStoreResult(
    DriverShiftStoreStatus Status,
    string? ConflictingDriverName = null);

public interface IDriverShiftStore
{
    Task<DriverShiftStoreResult> SetAsync(
        DriverShift shift,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DriverShiftSummary>> ListForDateAsync(
        DateOnly shiftDate,
        CancellationToken cancellationToken);
}

public sealed record ManageDriverShiftResult(
    bool Succeeded,
    bool IsConflict,
    bool IsNotFound,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static ManageDriverShiftResult Success() =>
        new(true, false, false, new Dictionary<string, string[]>());

    public static ManageDriverShiftResult Failure(
        IReadOnlyDictionary<string, string[]> errors,
        bool isConflict = false,
        bool isNotFound = false) =>
        new(false, isConflict, isNotFound, errors);
}

public sealed class SetDriverShiftHandler(
    IDriverShiftStore driverShiftStore,
    BookingRules bookingRules)
{
    public async Task<ManageDriverShiftResult> HandleAsync(
        SetDriverShiftCommand command,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(command.DriverId))
        {
            errors["driverId"] = ["Choose a driver."];
        }

        if (!TimeOnly.TryParseExact(
                command.StartTime,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var startTime))
        {
            errors["startTime"] = ["Enter a valid time in 24-hour HH:mm format."];
        }

        if (!TimeOnly.TryParseExact(
                command.EndTime,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var endTime))
        {
            errors["endTime"] = ["Enter a valid time in 24-hour HH:mm format."];
        }

        if (command.VehicleId == Guid.Empty)
        {
            errors["vehicleId"] = ["Choose a vehicle."];
        }

        if (errors.Count > 0)
        {
            return ManageDriverShiftResult.Failure(errors);
        }

        var (collectionStart, collectionEnd) = GetCollectionHours();
        if (endTime <= startTime)
        {
            errors["endTime"] = ["End time must be later than start time."];
        }
        else if (startTime < collectionStart || endTime > collectionEnd)
        {
            errors["startTime"] = [
                $"Shift must be within collection hours ({collectionStart:HH\\:mm} to {collectionEnd:HH\\:mm})."
            ];
        }

        if (errors.Count > 0)
        {
            return ManageDriverShiftResult.Failure(errors);
        }

        var shift = new DriverShift(
            command.DriverId,
            command.ShiftDate,
            startTime,
            endTime,
            command.VehicleId);
        var result = await driverShiftStore.SetAsync(shift, cancellationToken);
        return result.Status switch
        {
            DriverShiftStoreStatus.Saved => ManageDriverShiftResult.Success(),
            DriverShiftStoreStatus.DriverNotFound => ManageDriverShiftResult.Failure(
                new Dictionary<string, string[]>
                {
                    ["driverId"] = ["The selected driver was not found."]
                },
                isNotFound: true),
            DriverShiftStoreStatus.VehicleNotFound => ManageDriverShiftResult.Failure(
                new Dictionary<string, string[]>
                {
                    ["vehicleId"] = ["The selected vehicle was not found."]
                },
                isNotFound: true),
            DriverShiftStoreStatus.VehicleUnavailable => ManageDriverShiftResult.Failure(
                new Dictionary<string, string[]>
                {
                    ["vehicleId"] = ["The selected vehicle is unavailable."]
                },
                isConflict: true),
            DriverShiftStoreStatus.VehicleAlreadyAssigned
                when !string.IsNullOrWhiteSpace(result.ConflictingDriverName) =>
                ManageDriverShiftResult.Failure(
                    new Dictionary<string, string[]>
                    {
                        ["vehicleId"] = [
                            $"This vehicle is already assigned to {result.ConflictingDriverName} on this date."
                        ]
                    },
                    isConflict: true),
            DriverShiftStoreStatus.VehicleAlreadyAssigned => throw new InvalidOperationException(
                "The driver shift store reported a vehicle conflict without the assigned driver's name."),
            DriverShiftStoreStatus.DriverAlreadyHasShift =>
                ManageDriverShiftResult.Failure(
                    new Dictionary<string, string[]>
                    {
                        ["driverId"] = ["This driver already has a shift on this date."]
                    },
                    isConflict: true),
            var status => throw new InvalidOperationException(
                $"Unexpected driver shift store status: {status}.")
        };
    }

    private (TimeOnly Start, TimeOnly End) GetCollectionHours()
    {
        if (!TimeOnly.TryParseExact(
                bookingRules.CollectionHours.Start,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var start)
            || !TimeOnly.TryParseExact(
                bookingRules.CollectionHours.End,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var end)
            || end <= start)
        {
            throw new InvalidOperationException(
                "Configured collection hours must be valid HH:mm times with an end after the start.");
        }

        return (start, end);
    }
}

public sealed class ListDriverShiftsHandler(IDriverShiftStore driverShiftStore)
{
    public Task<IReadOnlyList<DriverShiftSummary>> HandleAsync(
        DateOnly shiftDate,
        CancellationToken cancellationToken) =>
        driverShiftStore.ListForDateAsync(shiftDate, cancellationToken);
}
