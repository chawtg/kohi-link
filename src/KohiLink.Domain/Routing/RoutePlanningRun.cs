namespace KohiLink.Domain.Routing;

public enum RoutePlanningRunStatus
{
    Queued,
    Running,
    Completed,
    Failed
}

public sealed class RoutePlanningRun
{
    private readonly List<RoutePlanningUnassigned> _unassigned;

    public Guid Id { get; private set; }
    public DateOnly PickupDate { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public RoutePlanningRunStatus Status { get; private set; }
    public IReadOnlyCollection<RoutePlanningUnassigned> Unassigned => _unassigned;

    private RoutePlanningRun()
    {
        _unassigned = [];
    }

    public RoutePlanningRun(
        DateOnly pickupDate,
        DateTimeOffset createdAt)
        : this()
    {
        Id = Guid.NewGuid();
        PickupDate = pickupDate;
        CreatedAt = createdAt;
        Status = RoutePlanningRunStatus.Running;
    }

    public void Complete(IEnumerable<RoutePlanningUnassigned> unassigned)
    {
        if (Status != RoutePlanningRunStatus.Running)
        {
            throw new InvalidOperationException("Only a running planning run can be completed.");
        }

        foreach (var item in unassigned)
        {
            item.SetPlanningRunId(Id);
            _unassigned.Add(item);
        }
        Status = RoutePlanningRunStatus.Completed;
    }

    public void Fail()
    {
        if (Status != RoutePlanningRunStatus.Running)
        {
            throw new InvalidOperationException("Only a running planning run can be failed.");
        }

        Status = RoutePlanningRunStatus.Failed;
    }
}

public sealed class RoutePlanningUnassigned
{
    public Guid Id { get; private set; }
    public Guid PlanningRunId { get; private set; }
    public Guid BookingId { get; private set; }
    public string Reason { get; private set; }

    private RoutePlanningUnassigned()
    {
        Reason = string.Empty;
    }

    public RoutePlanningUnassigned(Guid bookingId, string reason)
        : this()
    {
        Id = Guid.NewGuid();
        BookingId = bookingId;
        Reason = reason;
    }

    internal void SetPlanningRunId(Guid planningRunId) => PlanningRunId = planningRunId;
}
