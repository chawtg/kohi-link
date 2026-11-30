using KohiLink.Application.Accounts;
using KohiLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KohiLink.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddKohiLinkInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<KohiLinkIdentityDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default must be configured.");
            options.UseNpgsql(connectionString);
        });
        return services.AddCustomerIdentity();
    }

    public static IServiceCollection AddCustomerIdentity(this IServiceCollection services)
    {
        services.AddIdentityCore<KohiLinkIdentityUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Password.RequiredLength = CustomerPasswordPolicy.MinimumLength;
                options.Password.RequiredUniqueChars = 0;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<KohiLinkIdentityDbContext>()
            .AddSignInManager();

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();
        services.AddAuthorization();

        services.AddScoped<ICustomerRegistrationStore, IdentityCustomerRegistrationStore>();
        services.AddScoped<ISignInStore, IdentitySignInStore>();
        return services;
    }
}
