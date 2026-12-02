using KohiLink.Domain.Fleet;

namespace KohiLink.Application.Fleet;

public sealed record CreateVehicleCommand(
    string Registration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3);

public sealed record UpdateVehicleCommand(
    Guid Id,
    string Registration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3,
    bool IsAvailable);

public sealed record VehicleSummary(
    Guid Id,
    string Registration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3,
    bool IsAvailable);

public enum VehicleStoreResult
{
    Saved,
    RegistrationAlreadyExists,
    NotFound
}

public interface IVehicleStore
{
    Task<VehicleStoreResult> CreateAsync(Vehicle vehicle, CancellationToken cancellationToken);

    Task<VehicleStoreResult> UpdateAsync(
        UpdateVehicleCommand command,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<VehicleSummary>> ListAsync(
        bool availableOnly,
        DateOnly? date,
        string? exceptDriverId,
        CancellationToken cancellationToken);
}

public sealed record ManageVehicleResult(
    bool Succeeded,
    bool IsConflict,
    bool IsNotFound,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static ManageVehicleResult Success() =>
        new(true, false, false, new Dictionary<string, string[]>());

    public static ManageVehicleResult Failure(
        IReadOnlyDictionary<string, string[]> errors,
        bool isConflict = false,
        bool isNotFound = false) =>
        new(false, isConflict, isNotFound, errors);
}

public sealed class CreateVehicleHandler(IVehicleStore vehicleStore)
{
    public const int MaximumRegistrationLength = 20;

    public async Task<ManageVehicleResult> HandleAsync(
        CreateVehicleCommand command,
        CancellationToken cancellationToken)
    {
        var registration = NormalizeRegistration(command.Registration);
        var errors = Validate(registration, command.MaxLoadKg, command.CargoVolumeM3);
        if (errors.Count > 0)
        {
            return ManageVehicleResult.Failure(errors);
        }

        var vehicle = new Vehicle(registration, command.MaxLoadKg, command.CargoVolumeM3);
        return await vehicleStore.CreateAsync(vehicle, cancellationToken) switch
        {
            VehicleStoreResult.Saved => ManageVehicleResult.Success(),
            VehicleStoreResult.RegistrationAlreadyExists => DuplicateRegistration(),
            var result => throw new InvalidOperationException(
                $"Unexpected vehicle creation result: {result}.")
        };
    }

    internal static string NormalizeRegistration(string? registration) =>
        registration?.Trim().ToUpperInvariant() ?? string.Empty;

    internal static Dictionary<string, string[]> Validate(
        string registration,
        decimal maxLoadKg,
        decimal cargoVolumeM3)
    {
        var errors = new Dictionary<string, string[]>();
        if (registration.Length == 0)
        {
            errors["registration"] = ["Registration is required."];
        }
        else if (registration.Length > MaximumRegistrationLength)
        {
            errors["registration"] = [
                $"Registration must be {MaximumRegistrationLength} characters or fewer."
            ];
        }

        if (maxLoadKg <= 0)
        {
            errors["maxLoadKg"] = ["Load must be greater than 0."];
        }

        if (cargoVolumeM3 <= 0)
        {
            errors["cargoVolumeM3"] = ["Cargo volume must be greater than 0."];
        }

        return errors;
    }

    internal static ManageVehicleResult DuplicateRegistration() =>
        ManageVehicleResult.Failure(
            new Dictionary<string, string[]>
            {
                ["registration"] = ["A vehicle with this registration already exists."]
            },
            isConflict: true);
}

public sealed class UpdateVehicleHandler(IVehicleStore vehicleStore)
{
    public async Task<ManageVehicleResult> HandleAsync(
        UpdateVehicleCommand command,
        CancellationToken cancellationToken)
    {
        var normalizedCommand = command with
        {
            Registration = CreateVehicleHandler.NormalizeRegistration(command.Registration)
        };
        var errors = CreateVehicleHandler.Validate(
            normalizedCommand.Registration,
            normalizedCommand.MaxLoadKg,
            normalizedCommand.CargoVolumeM3);
        if (errors.Count > 0)
        {
            return ManageVehicleResult.Failure(errors);
        }

        return await vehicleStore.UpdateAsync(normalizedCommand, cancellationToken) switch
        {
            VehicleStoreResult.Saved => ManageVehicleResult.Success(),
            VehicleStoreResult.RegistrationAlreadyExists =>
                CreateVehicleHandler.DuplicateRegistration(),
            VehicleStoreResult.NotFound => ManageVehicleResult.Failure(
                new Dictionary<string, string[]>(),
                isNotFound: true),
            var result => throw new InvalidOperationException(
                $"Unexpected vehicle update result: {result}.")
        };
    }
}

public sealed class ListVehiclesHandler(IVehicleStore vehicleStore)
{
    public Task<IReadOnlyList<VehicleSummary>> HandleAsync(
        bool availableOnly,
        DateOnly? date,
        string? exceptDriverId,
        CancellationToken cancellationToken) =>
        vehicleStore.ListAsync(availableOnly, date, exceptDriverId, cancellationToken);
}
