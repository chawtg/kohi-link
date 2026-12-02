using KohiLink.Application.Fleet;
using KohiLink.Domain.Fleet;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KohiLink.Infrastructure.Fleet;

public sealed class EfVehicleStore(KohiLinkIdentityDbContext dbContext) : IVehicleStore
{
    private const string RegistrationIndexName = "IX_vehicles_Registration";

    public async Task<VehicleStoreResult> CreateAsync(
        Vehicle vehicle,
        CancellationToken cancellationToken)
    {
        await dbContext.Vehicles.AddAsync(vehicle, cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return VehicleStoreResult.Saved;
        }
        catch (DbUpdateException exception) when (IsRegistrationConflict(exception))
        {
            dbContext.Entry(vehicle).State = EntityState.Detached;
            return VehicleStoreResult.RegistrationAlreadyExists;
        }
    }

    public async Task<VehicleStoreResult> UpdateAsync(
        UpdateVehicleCommand command,
        CancellationToken cancellationToken)
    {
        var vehicle = await dbContext.Vehicles.SingleOrDefaultAsync(
            item => item.Id == command.Id,
            cancellationToken);
        if (vehicle is null)
        {
            return VehicleStoreResult.NotFound;
        }

        vehicle.UpdateDetails(
            command.Registration,
            command.MaxLoadKg,
            command.CargoVolumeM3,
            command.IsAvailable);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return VehicleStoreResult.Saved;
        }
        catch (DbUpdateException exception) when (IsRegistrationConflict(exception))
        {
            dbContext.Entry(vehicle).State = EntityState.Unchanged;
            return VehicleStoreResult.RegistrationAlreadyExists;
        }
    }

    public async Task<IReadOnlyList<VehicleSummary>> ListAsync(
        bool availableOnly,
        DateOnly? date,
        string? exceptDriverId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Vehicles.AsNoTracking().AsQueryable();
        if (availableOnly)
        {
            query = query.Where(vehicle => vehicle.IsAvailable);
        }

        if (date.HasValue)
        {
            query = query.Where(vehicle => !dbContext.DriverShifts.Any(
                shift => shift.VehicleId == vehicle.Id
                    && shift.ShiftDate == date.Value
                    && shift.DriverId != exceptDriverId));
        }

        return await query
            .OrderBy(vehicle => vehicle.Registration)
            .Select(vehicle => new VehicleSummary(
                vehicle.Id,
                vehicle.Registration,
                vehicle.MaxLoadKg,
                vehicle.CargoVolumeM3,
                vehicle.IsAvailable))
            .ToArrayAsync(cancellationToken);
    }

    private static bool IsRegistrationConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: RegistrationIndexName
        };
}
