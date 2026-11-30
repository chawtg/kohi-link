using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace KohiLink.Infrastructure.Identity;

public sealed class KohiLinkIdentityDbContext(DbContextOptions<KohiLinkIdentityDbContext> options)
    : IdentityDbContext<KohiLinkIdentityUser>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<KohiLinkIdentityUser>()
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique()
            .HasDatabaseName("EmailIndex");

        builder.Entity<IdentityRole>().HasData(new IdentityRole
        {
            Id = "customer-role",
            Name = IdentityRoles.Customer,
            NormalizedName = "CUSTOMER",
            ConcurrencyStamp = "customer-role"
        });
    }
}
