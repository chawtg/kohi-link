using KohiLink.Application.Accounts;
using KohiLink.Application.Bookings;
using KohiLink.Application.Fleet;
using KohiLink.Application.Routing;
using KohiLink.Infrastructure.Bookings;
using KohiLink.Infrastructure.Fleet;
using KohiLink.Infrastructure.Identity;
using KohiLink.Infrastructure.Notifications;
using KohiLink.Infrastructure.Routing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddKohiLinkInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var dataProtectionKeysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
        {
            Directory.CreateDirectory(dataProtectionKeysPath);
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
                .SetApplicationName("KohiLink");
        }

        services.AddDbContext<KohiLinkIdentityDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default must be configured.");
            options.UseNpgsql(connectionString);
        });
        services.Configure<OpenRouteServiceOptions>(
            configuration.GetSection(OpenRouteServiceOptions.SectionName));
        services.Configure<RoutePlannerOptions>(
            configuration.GetSection(RoutePlannerOptions.SectionName));
        services.Configure<EmailNotificationOptions>(
            configuration.GetSection(EmailNotificationOptions.SectionName));
        services.AddHttpClient<ResendEmailClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.resend.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddHttpClient<IAddressGeocoder, OpenRouteServiceGeocoder>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouteServiceOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseAddress);
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddHttpClient<IRoutePlanner, OrsRoutePlanner>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<RoutePlannerOptions>>().Value;
            client.BaseAddress = new Uri(options.OpenRouteService.BaseAddress);
            client.Timeout = TimeSpan.FromSeconds(25);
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
        services.ConfigureApplicationCookie(options =>
        {
            options.Events.OnRedirectToLogin = context =>
            {
                if (!context.Request.Path.StartsWithSegments("/api"))
                {
                    context.Response.Redirect(context.RedirectUri);
                    return Task.CompletedTask;
                }

                return WriteAuthorizationProblemAsync(
                    context,
                    StatusCodes.Status401Unauthorized,
                    "Authentication is required.");
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                if (!context.Request.Path.StartsWithSegments("/api"))
                {
                    context.Response.Redirect(context.RedirectUri);
                    return Task.CompletedTask;
                }

                return WriteAuthorizationProblemAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "You are not authorised to access this resource.");
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(
                IdentityPolicies.CustomerOnly,
                policy => policy.RequireRole(IdentityRoles.Customer));
            options.AddPolicy(
                IdentityPolicies.DriverOnly,
                policy => policy.RequireRole(IdentityRoles.Driver));
            options.AddPolicy(
                IdentityPolicies.CoordinatorOnly,
                policy => policy.RequireRole(IdentityRoles.Coordinator));
        });

        services.AddScoped<ICustomerRegistrationStore, IdentityCustomerRegistrationStore>();
        services.AddScoped<IDriverAccountsStore, IdentityDriverAccountsStore>();
        services.AddScoped<ISignInStore, IdentitySignInStore>();
        services.AddScoped<ITemporaryPasswordChangeStore, IdentityTemporaryPasswordChangeStore>();
        services.AddScoped<IBookingStore, EfBookingStore>();
        services.AddScoped<ICustomerBookingReader, EfBookingStore>();
        services.AddScoped<ICustomerBookingStore, EfBookingStore>();
        services.AddScoped<ICoordinatorBookingStore, EfBookingStore>();
        services.AddScoped<IBookingStatusNotificationService, ResendBookingStatusNotificationService>();
        services.AddScoped<IVehicleStore, EfVehicleStore>();
        services.AddScoped<IDriverShiftStore, EfDriverShiftStore>();
        services.AddScoped<IManualRouteStore, EfManualRouteStore>();
        services.AddScoped<IRouteSuggestionStore, EfRouteSuggestionStore>();
        services.AddScoped<IdentityCoordinatorBootstrapper>();
        return services;
    }

    private static Task WriteAuthorizationProblemAsync(
        RedirectContext<CookieAuthenticationOptions> context,
        int statusCode,
        string detail)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = statusCode,
                Title = "Not authorised",
                Detail = detail
            });
    }
}
