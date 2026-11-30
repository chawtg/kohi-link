namespace KohiLink.Infrastructure.Identity;

public static class IdentityRoles
{
    public const string Customer = "Customer";
    public const string Driver = "Driver";
    public const string Coordinator = "Coordinator";
}

public static class IdentityPolicies
{
    public const string CustomerOnly = "CustomerOnly";
    public const string DriverOnly = "DriverOnly";
    public const string CoordinatorOnly = "CoordinatorOnly";
}
