namespace KohiLink.Domain.Bookings;

public enum PickupFailureReason
{
    CustomerNotAvailable,
    ItemsNotReady,
    WrongOrInaccessibleAddress,
    AccessProblem,
    Other
}
