using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using KohiLink.Api.Endpoints;
using KohiLink.Application.Accounts;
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

public sealed class DriverAccountTests
{
    [Fact]
    public async Task Drivers_CustomerCannotCreateOrListAccounts()
    {
        using var factory = new DriverAccountsApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var listResponse = await client.GetAsync("/api/coordinator/drivers");
        var createResponse = await client.PostAsJsonAsync(
            "/api/coordinator/drivers",
            new CreateDriverRequest("Sam Driver", "sam@example.com", "temp1234"));

        Assert.Equal(HttpStatusCode.Forbidden, listResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, createResponse.StatusCode);
    }

    [Fact]
    public async Task Drivers_CoordinatorCreatesAccountAndSeesItInList()
    {
        using var factory = new DriverAccountsApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var createResponse = await client.PostAsJsonAsync(
            "/api/coordinator/drivers",
            new CreateDriverRequest("Sam Driver", "sam@example.com", "temp1234"));
        var listResponse = await client.GetAsync("/api/coordinator/drivers");
        var drivers = await listResponse.Content.ReadFromJsonAsync<DriverAccount[]>();

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Collection(
            drivers!,
            driver =>
            {
                Assert.Equal("Sam Driver", driver.Name);
                Assert.Equal("sam@example.com", driver.Email);
            });
    }

    [Fact]
    public async Task Drivers_DuplicateEmailReturnsConflict()
    {
        using var factory = new DriverAccountsApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);
        var request = new CreateDriverRequest("Sam Driver", "sam@example.com", "temp1234");
        await client.PostAsJsonAsync("/api/coordinator/drivers", request);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/drivers",
            request with { Name = "Another Driver" });
        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Email already in use.", content);
    }

    [Fact]
    public async Task Drivers_MissingNameAndEmailReturnsFieldErrors()
    {
        using var factory = new DriverAccountsApplicationFactory();
        using var client = factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Coordinator);

        var response = await client.PostAsJsonAsync(
            "/api/coordinator/drivers",
            new CreateDriverRequest("", "", "temp1234"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("errors");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("email", out _));
    }

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}

public sealed class DriverAccountsApplicationFactory : WebApplicationFactory<Program>
{
    public RecordingDriverAccountsStore Store { get; } = new();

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
            services.RemoveAll<IDriverAccountsStore>();
            services.AddSingleton<IDriverAccountsStore>(Store);
            services.AddSingleton<IStartupFilter, DriverAccountTestEndpointsStartupFilter>();
        });
    }
}

public sealed class RecordingDriverAccountsStore : IDriverAccountsStore
{
    private readonly List<DriverAccount> _drivers = [];

    public Task<DriverAccountCreationStoreResult> CreateAsync(
        CreateDriverCommand command,
        CancellationToken cancellationToken)
    {
        if (_drivers.Any(driver => string.Equals(
                driver.Email,
                command.Email,
                StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult(DriverAccountCreationStoreResult.EmailAlreadyInUse);
        }

        _drivers.Add(new DriverAccount(
            Guid.NewGuid().ToString(),
            command.Name,
            command.Email));
        return Task.FromResult(DriverAccountCreationStoreResult.Created);
    }

    public Task<IReadOnlyList<DriverAccount>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DriverAccount>>(_drivers.ToArray());
}

internal sealed class DriverAccountTestEndpointsStartupFilter : IStartupFilter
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
