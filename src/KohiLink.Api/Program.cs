using KohiLink.Api.Endpoints;
using KohiLink.Application.Accounts;
using KohiLink.Application.Bookings;
using KohiLink.Application.Fleet;
using KohiLink.Application.Routing;
using KohiLink.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<RegisterCustomerHandler>();
builder.Services.AddScoped<CreateDriverHandler>();
builder.Services.AddScoped<ListDriversHandler>();
builder.Services.AddScoped<ChangeTemporaryPasswordHandler>();
builder.Services.AddScoped<SignInHandler>();
builder.Services.AddScoped<CreateBookingHandler>();
builder.Services.AddScoped<CancelCustomerBookingHandler>();
builder.Services.AddScoped<RescheduleCustomerBookingHandler>();
builder.Services.AddScoped<ListCoordinatorBookingsHandler>();
builder.Services.AddScoped<CreateVehicleHandler>();
builder.Services.AddScoped<UpdateVehicleHandler>();
builder.Services.AddScoped<ListVehiclesHandler>();
builder.Services.AddScoped<SetDriverShiftHandler>();
builder.Services.AddScoped<ListDriverShiftsHandler>();
builder.Services.AddScoped<ListManualPickupsHandler>();
builder.Services.AddScoped<ListManualRouteDriversHandler>();
builder.Services.AddScoped<ListCoordinatorRoutesHandler>();
builder.Services.AddScoped<GetDriverRouteHandler>();
builder.Services.AddScoped<UpdateDriverStopHandler>();
builder.Services.AddScoped<AssignManualRouteHandler>();
builder.Services.AddScoped<ReorderManualRouteHandler>();
builder.Services.AddScoped<SuggestRoutesHandler>();
builder.Services.AddScoped<MoveSuggestedStopHandler>();
builder.Services.AddScoped<ApproveRouteHandler>();
builder.Services.AddScoped<GetLatestRouteSuggestionHandler>();
builder.Services.AddScoped<GetCoordinatorBookingHandler>();
builder.Services.AddScoped<GetCoordinatorBookingStatusHistoryHandler>();
builder.Services.AddScoped<AcceptCoordinatorBookingHandler>();
builder.Services.AddScoped<ListCustomerBookingsHandler>();
builder.Services.AddScoped<GetCustomerBookingDetailsHandler>();
var bookingRules = builder.Configuration.GetSection("BusinessRules").Get<BookingRules>()
    ?? throw new InvalidOperationException("BusinessRules must be configured.");
builder.Services.AddSingleton(bookingRules);
var routePlanningRules = builder.Configuration
    .GetSection("BusinessRules:RoutePlanning")
    .Get<RoutePlanningRules>()
    ?? throw new InvalidOperationException("BusinessRules:RoutePlanning must be configured.");
builder.Services.AddSingleton(routePlanningRules);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddKohiLinkInfrastructure(builder.Configuration);
if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.Cookie.SameSite = SameSiteMode.None;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    });
}

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.MapCustomerRegistration();
app.MapDriverAccounts();
app.MapTemporaryPasswordChange();
app.MapSignIn();
app.MapCustomerBookings();
app.MapCoordinatorBookings();
app.MapVehicles();
app.MapDriverShifts();
app.MapManualRoutes();

if (!app.Environment.IsEnvironment("Testing"))
{
    await app.Services.MigrateDatabaseAsync();
}

await app.RunAsync();

public partial class Program { }
