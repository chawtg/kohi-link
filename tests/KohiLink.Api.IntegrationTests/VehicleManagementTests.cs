using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using KohiLink.Api.Endpoints;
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

public sealed class VehicleManagementTests
{
    [Fact]
    public async Task Vehicles_CoordinatorCreatesVehicleAndSeesItInList()
    {
        using var factory = new VehicleManagementApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var createResponse = await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest(" abc123 ", 800m, 6m));
        var listResponse = await client.GetAsync("/api/coordinator/vehicles");
        var vehicles = await listResponse.Content.ReadFromJsonAsync<VehicleSummary[]>();

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Collection(
            vehicles!,
            vehicle =>
            {
                Assert.Equal("ABC123", vehicle.Registration);
                Assert.Equal(800m, vehicle.MaxLoadKg);
                Assert.Equal(6m, vehicle.CargoVolumeM3);
                Assert.True(vehicle.IsAvailable);
            });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Vehicles_NonPositiveMaximumLoadReturnsFieldError(decimal maxLoadKg)
    {
        using var factory = new VehicleManagementApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest("ABC123", maxLoadKg, 6m));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("errors");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            "Load must be greater than 0.",
            errors.GetProperty("maxLoadKg").EnumerateArray().Select(error => error.GetString()));
    }

    [Fact]
    public async Task Vehicles_DuplicateRegistrationReturnsConflict()
    {
        using var factory = new VehicleManagementApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);
        await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest("ABC123", 800m, 6m));

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest(" abc123 ", 1000m, 8m));
        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("A vehicle with this registration already exists.", content);
    }

    [Fact]
    public async Task Vehicles_UnavailableVehicleIsExcludedFromAvailableList()
    {
        using var factory = new VehicleManagementApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);
        await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest("ABC123", 800m, 6m));
        var vehicle = Assert.Single(await GetVehiclesAsync(client));

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/coordinator/vehicles/{vehicle.Id}",
            new UpdateVehicleRequest("ABC123", 800m, 6m, false));
        var availableResponse = await client.GetAsync("/api/coordinator/vehicles/available");
        var availableVehicles = await availableResponse.Content.ReadFromJsonAsync<VehicleSummary[]>();
        var allVehicles = await GetVehiclesAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, updateResponse.StatusCode);
        Assert.Empty(availableVehicles!);
        Assert.False(Assert.Single(allVehicles).IsAvailable);
    }

    [Fact]
    public async Task Vehicles_CoordinatorCanEditCapacity()
    {
        using var factory = new VehicleManagementApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);
        await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest("ABC123", 800m, 6m));
        var vehicle = Assert.Single(await GetVehiclesAsync(client));

        var response = await client.PutAsJsonAsync(
            $"/api/coordinator/vehicles/{vehicle.Id}",
            new UpdateVehicleRequest("ABC123", 1000m, 8m, true));
        var updatedVehicle = Assert.Single(await GetVehiclesAsync(client));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1000m, updatedVehicle.MaxLoadKg);
        Assert.Equal(8m, updatedVehicle.CargoVolumeM3);
    }

    [Fact]
    public async Task Vehicles_CustomerCannotManageVehicles()
    {
        using var factory = new VehicleManagementApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var listResponse = await client.GetAsync("/api/coordinator/vehicles");
        var createResponse = await client.PostAsJsonAsync(
            "/api/coordinator/vehicles",
            new CreateVehicleRequest("ABC123", 800m, 6m));

        Assert.Equal(HttpStatusCode.Forbidden, listResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, createResponse.StatusCode);
    }

    private static async Task<VehicleSummary[]> GetVehiclesAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/coordinator/vehicles");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<VehicleSummary[]>())!;
    }

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}

public sealed class VehicleManagementApplicationFactory : WebApplicationFactory<Program>
{
    public RecordingVehicleStore Store { get; } = new();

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
            services.RemoveAll<IVehicleStore>();
            services.AddSingleton<IVehicleStore>(Store);
            services.AddSingleton<IStartupFilter, VehicleManagementTestEndpointsStartupFilter>();
        });
    }
}

public sealed class RecordingVehicleStore : IVehicleStore
{
    private readonly List<VehicleSummary> _vehicles = [];

    public Task<VehicleStoreResult> CreateAsync(Vehicle vehicle, CancellationToken cancellationToken)
    {
        if (_vehicles.Any(item => item.Registration == vehicle.Registration))
        {
            return Task.FromResult(VehicleStoreResult.RegistrationAlreadyExists);
        }

        _vehicles.Add(new VehicleSummary(
            vehicle.Id,
            vehicle.Registration,
            vehicle.MaxLoadKg,
            vehicle.CargoVolumeM3,
            vehicle.IsAvailable));
        return Task.FromResult(VehicleStoreResult.Saved);
    }

    public Task<VehicleStoreResult> UpdateAsync(
        UpdateVehicleCommand command,
        CancellationToken cancellationToken)
    {
        var index = _vehicles.FindIndex(vehicle => vehicle.Id == command.Id);
        if (index < 0)
        {
            return Task.FromResult(VehicleStoreResult.NotFound);
        }

        if (_vehicles.Any(vehicle =>
                vehicle.Id != command.Id &&
                vehicle.Registration == command.Registration))
        {
            return Task.FromResult(VehicleStoreResult.RegistrationAlreadyExists);
        }

        _vehicles[index] = new VehicleSummary(
            command.Id,
            command.Registration,
            command.MaxLoadKg,
            command.CargoVolumeM3,
            command.IsAvailable);
        return Task.FromResult(VehicleStoreResult.Saved);
    }

    public Task<IReadOnlyList<VehicleSummary>> ListAsync(
        bool availableOnly,
        DateOnly? date,
        string? exceptDriverId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<VehicleSummary>>(
            _vehicles
                .Where(vehicle => !availableOnly || vehicle.IsAvailable)
                .OrderBy(vehicle => vehicle.Registration)
                .ToArray());
}

internal sealed class VehicleManagementTestEndpointsStartupFilter : IStartupFilter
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
