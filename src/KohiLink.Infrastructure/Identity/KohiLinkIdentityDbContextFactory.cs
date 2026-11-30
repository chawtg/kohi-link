using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KohiLink.Infrastructure.Identity;

public sealed class KohiLinkIdentityDbContextFactory : IDesignTimeDbContextFactory<KohiLinkIdentityDbContext>
{
    public KohiLinkIdentityDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=kohilink;Username=kohilink";
        var options = new DbContextOptionsBuilder<KohiLinkIdentityDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new KohiLinkIdentityDbContext(options);
    }
}
