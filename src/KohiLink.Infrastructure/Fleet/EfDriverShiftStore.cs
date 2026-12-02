using KohiLink.Application.Fleet;
using KohiLink.Domain.Fleet;
using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KohiLink.Infrastructure.Fleet;

public sealed class EfDriverShiftStore(KohiLinkIdentityDbContext dbContext) : IDriverShiftStore
{
    private const string DriverDateIndexName = "IX_driver_shifts_DriverId_ShiftDate";
    private const string VehicleDateIndexName = "IX_driver_shifts_VehicleId_ShiftDate";

    public async Task<DriverShiftStoreResult> SetAsync(
        DriverShift shift,
        CancellationToken cancellationToken)
    {
        var isDriver = await (
            from user in dbContext.Users
            join userRole in dbContext.UserRoles on user.Id equals userRole.UserId
            join role in dbContext.Roles on userRole.RoleId equals role.Id
            where user.Id == shift.DriverId && role.Name == IdentityRoles.Driver
            select user.Id).AnyAsync(cancellationToken);
        if (!isDriver)
        {
            return new(DriverShiftStoreStatus.DriverNotFound);
        }

        var vehicle = await dbContext.Vehicles.SingleOrDefaultAsync(
            item => item.Id == shift.VehicleId,
            cancellationToken);
        if (vehicle is null)
        {
            return new(DriverShiftStoreStatus.VehicleNotFound);
        }

        if (!vehicle.IsAvailable)
        {
            return new(DriverShiftStoreStatus.VehicleUnavailable);
        }

        var assignedDriverName = await FindVehicleAssignmentAsync(
            shift.VehicleId,
            shift.ShiftDate,
            shift.DriverId,
            cancellationToken);
        if (assignedDriverName is not null)
        {
            return new(DriverShiftStoreStatus.VehicleAlreadyAssigned, assignedDriverName);
        }

        var existingShift = await dbContext.DriverShifts.SingleOrDefaultAsync(
            item => item.DriverId == shift.DriverId && item.ShiftDate == shift.ShiftDate,
            cancellationToken);
        if (existingShift is null)
        {
            await dbContext.DriverShifts.AddAsync(shift, cancellationToken);
        }
        else
        {
            existingShift.UpdateShift(shift.StartTime, shift.EndTime, shift.VehicleId);
            shift = existingShift;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return new(DriverShiftStoreStatus.Saved);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            dbContext.Entry(shift).State = EntityState.Detached;
            if (IsConstraint(exception, VehicleDateIndexName))
            {
                var conflictingDriverName = await FindVehicleAssignmentAsync(
                    shift.VehicleId,
                    shift.ShiftDate,
                    shift.DriverId,
                    cancellationToken);
                if (conflictingDriverName is null)
                {
                    throw new InvalidOperationException(
                        "A vehicle shift conflict occurred, but the assigned driver could not be found.",
                        exception);
                }

                return new(
                    DriverShiftStoreStatus.VehicleAlreadyAssigned,
                    conflictingDriverName);
            }

            if (IsConstraint(exception, DriverDateIndexName))
            {
                return new(DriverShiftStoreStatus.DriverAlreadyHasShift);
            }

            throw;
        }
    }

    public async Task<IReadOnlyList<DriverShiftSummary>> ListForDateAsync(
        DateOnly shiftDate,
        CancellationToken cancellationToken) =>
        await (
            from shift in dbContext.DriverShifts.AsNoTracking()
            join driver in dbContext.Users on shift.DriverId equals driver.Id
            join vehicle in dbContext.Vehicles on shift.VehicleId equals vehicle.Id
            where shift.ShiftDate == shiftDate
            orderby driver.FullName
            select new DriverShiftSummary(
                shift.DriverId,
                driver.FullName,
                shift.ShiftDate,
                shift.StartTime,
                shift.EndTime,
                shift.VehicleId,
                vehicle.Registration))
        .ToArrayAsync(cancellationToken);

    private Task<string?> FindVehicleAssignmentAsync(
        Guid vehicleId,
        DateOnly shiftDate,
        string exceptDriverId,
        CancellationToken cancellationToken) =>
        (
            from shift in dbContext.DriverShifts.AsNoTracking()
            join driver in dbContext.Users on shift.DriverId equals driver.Id
            where shift.VehicleId == vehicleId
                && shift.ShiftDate == shiftDate
                && shift.DriverId != exceptDriverId
            select driver.FullName)
        .FirstOrDefaultAsync(cancellationToken);

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        };

    private static bool IsConstraint(DbUpdateException exception, string constraintName) =>
        exception.InnerException is PostgresException
        {
            ConstraintName: var actualConstraintName
        } && actualConstraintName == constraintName;
}
