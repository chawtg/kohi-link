namespace KohiLink.Domain.Fleet;

public sealed class DriverShift
{
    public Guid Id { get; private set; }
    public string DriverId { get; private set; }
    public DateOnly ShiftDate { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public Guid VehicleId { get; private set; }

    private DriverShift()
    {
        DriverId = string.Empty;
    }

    public DriverShift(
        string driverId,
        DateOnly shiftDate,
        TimeOnly startTime,
        TimeOnly endTime,
        Guid vehicleId)
    {
        Id = Guid.NewGuid();
        DriverId = driverId;
        ShiftDate = shiftDate;
        StartTime = startTime;
        EndTime = endTime;
        VehicleId = vehicleId;
    }

    public void UpdateShift(TimeOnly startTime, TimeOnly endTime, Guid vehicleId)
    {
        StartTime = startTime;
        EndTime = endTime;
        VehicleId = vehicleId;
    }
}
