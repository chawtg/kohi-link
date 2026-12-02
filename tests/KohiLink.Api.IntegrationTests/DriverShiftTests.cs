using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using KohiLink.Api.Endpoints;
using KohiLink.Application.Accounts;
using KohiLink.Application.Fleet;
using KohiLink.Domain.Fleet;
using KohiLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KohiLink.Api.IntegrationTests;

public sealed class DriverShiftTests
{
    private static readonly DateOnly ShiftDate = new(2026, 12, 15);

    [Fact]
    public async Task Shifts_CoordinatorSetsShiftAndListsWorkingDriver()
    {
        using var factory = new DriverShiftApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var saveResponse = await client.PostAsJsonAsync(
            "/api/coordinator/shifts",
            ValidRequest("driver-1"));
        var listResponse = await client.GetAsync(
            $"/api/coordinator/shifts?date={ShiftDate:yyyy-MM-dd}");
        var shifts = await listResponse.Content.ReadFromJsonAsync<DriverShiftSummary[]>();

        Assert.Equal(HttpStatusCode.NoContent, saveResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var shift = Assert.Single(shifts!);
        Assert.Equal("driver-1", shift.DriverId);
        Assert.Equal("Sam Driver", shift.DriverName);
        Assert.Equal(ShiftDate, shift.ShiftDate);
        Assert.Equal(new TimeOnly(9, 0), shift.StartTime);
        Assert.Equal(new TimeOnly(17, 0), shift.EndTime);
        Assert.Equal("VAN123", shift.VehicleRegistration);
    }

    [Theory]
    [InlineData("09:00", "09:00")]
    [InlineData("10:00", "09:00")]
    public async Task Shifts_EndNotAfterStartReturnsFieldError(string start, string end)
    {
        using var factory = new DriverShiftApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/shifts",
            ValidRequest("driver-1") with { StartTime = start, EndTime = end });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("End time must be later than start time.", body);
    }

    [Theory]
    [InlineData("08:59", "17:00")]
    [InlineData("09:00", "17:01")]
    public async Task Shifts_OutsideCollectionHoursReturnsConfiguredHoursMessage(
        string start,
        string end)
    {
        using var factory = new DriverShiftApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/shifts",
            ValidRequest("driver-1") with { StartTime = start, EndTime = end });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("09:00 to 17:00", body);
    }

    [Fact]
    public async Task Shifts_VehicleAssignedToAnotherDriverReturnsTheirName()
    {
        using var factory = new DriverShiftApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);
        await client.PostAsJsonAsync(
            "/api/coordinator/shifts",
            ValidRequest("driver-1"));

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/shifts",
            ValidRequest("driver-2"));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Sam Driver", body);
    }

    [Fact]
    public async Task Drivers_AvailableForDateIncludesOnlyScheduledDrivers()
    {
        using var factory = new DriverShiftApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);
        await client.PostAsJsonAsync(
            "/api/coordinator/shifts",
            ValidRequest("driver-1"));

        var response = await client.GetAsync(
            $"/api/coordinator/drivers/available?date={ShiftDate:yyyy-MM-dd}");
        var drivers = await response.Content.ReadFromJsonAsync<DriverShiftSummary[]>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("driver-1", Assert.Single(drivers!).DriverId);
    }

    private static SetDriverShiftRequest ValidRequest(string driverId) =>
        new(driverId, ShiftDate, "09:00", "17:00", DriverShiftApplicationFactory.VehicleId);

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}

public sealed class DriverShiftApplicationFactory : WebApplicationFactory<Program>
{
    public static readonly Guid VehicleId = Guid.Parse("8878b9b5-dbf6-46fb-8e10-3a4b1b10e561");
    public RecordingDriverShiftStore ShiftStore { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=kohilink;Username=kohilink"
            }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDriverShiftStore>();
            services.RemoveAll<IDriverAccountsStore>();
            services.RemoveAll<IVehicleStore>();
            services.AddSingleton<IDriverShiftStore>(ShiftStore);
            services.AddSingleton<IDriverAccountsStore, TestDriverAccountsStore>();
            services.AddSingleton<IVehicleStore, TestVehicleStore>();
            services.AddSingleton<IStartupFilter, DriverShiftTestEndpointsStartupFilter>();
        });
    }
}

public sealed class RecordingDriverShiftStore : IDriverShiftStore
{
    private readonly List<DriverShift> _shifts = [];

    public Task<DriverShiftStoreResult> SetAsync(
        DriverShift shift,
        CancellationToken cancellationToken)
    {
        if (shift.DriverId is not ("driver-1" or "driver-2"))
        {
            return Task.FromResult(new DriverShiftStoreResult(DriverShiftStoreStatus.DriverNotFound));
        }

        var duplicateVehicleShift = _shifts.FirstOrDefault(existing =>
            existing.ShiftDate == shift.ShiftDate
            && existing.VehicleId == shift.VehicleId
            && existing.DriverId != shift.DriverId);
        if (duplicateVehicleShift is not null)
        {
            var name = duplicateVehicleShift.DriverId == "driver-1" ? "Sam Driver" : "Alex Driver";
            return Task.FromResult(new DriverShiftStoreResult(
                DriverShiftStoreStatus.VehicleAlreadyAssigned,
                name));
        }

        var existingShift = _shifts.SingleOrDefault(existing =>
            existing.DriverId == shift.DriverId && existing.ShiftDate == shift.ShiftDate);
        if (existingShift is null)
        {
            _shifts.Add(shift);
        }
        else
        {
            existingShift.UpdateShift(shift.StartTime, shift.EndTime, shift.VehicleId);
        }

        return Task.FromResult(new DriverShiftStoreResult(DriverShiftStoreStatus.Saved));
    }

    public Task<IReadOnlyList<DriverShiftSummary>> ListForDateAsync(
        DateOnly shiftDate,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DriverShiftSummary> result = _shifts
            .Where(shift => shift.ShiftDate == shiftDate)
            .Select(shift => new DriverShiftSummary(
                shift.DriverId,
                shift.DriverId == "driver-1" ? "Sam Driver" : "Alex Driver",
                shift.ShiftDate,
                shift.StartTime,
                shift.EndTime,
                shift.VehicleId,
                "VAN123"))
            .ToArray();
        return Task.FromResult(result);
    }
}

internal sealed class TestDriverAccountsStore : IDriverAccountsStore
{
    public Task<DriverAccountCreationStoreResult> CreateAsync(
        CreateDriverCommand command,
        CancellationToken cancellationToken) =>
        Task.FromResult(DriverAccountCreationStoreResult.Created);

    public Task<IReadOnlyList<DriverAccount>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DriverAccount>>(
        [
            new("driver-1", "Sam Driver", "sam@example.com"),
            new("driver-2", "Alex Driver", "alex@example.com")
        ]);
}

internal sealed class TestVehicleStore : IVehicleStore
{
    public Task<VehicleStoreResult> CreateAsync(Vehicle vehicle, CancellationToken cancellationToken) =>
        Task.FromResult(VehicleStoreResult.Saved);

    public Task<VehicleStoreResult> UpdateAsync(
        UpdateVehicleCommand command,
        CancellationToken cancellationToken) =>
        Task.FromResult(VehicleStoreResult.Saved);

    public Task<IReadOnlyList<VehicleSummary>> ListAsync(
        bool availableOnly,
        DateOnly? date,
        string? exceptDriverId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<VehicleSummary>>(
        [
            new(
                DriverShiftApplicationFactory.VehicleId,
                "VAN123",
                800m,
                6m,
                true)
        ]);
}

internal sealed class DriverShiftTestEndpointsStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapPost("/test/sign-in/{role}", async (string role, HttpContext context) =>
                {
                    var identity = new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, "test-user"),
                            new Claim(ClaimTypes.Role, role)
                        ],
                        IdentityConstants.ApplicationScheme);
                    await context.SignInAsync(
                        IdentityConstants.ApplicationScheme,
                        new ClaimsPrincipal(identity));
                    return Results.NoContent();
                });
            });
        };
}
