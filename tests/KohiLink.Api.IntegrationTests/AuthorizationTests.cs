using System.Net;
using System.Security.Claims;
using System.Text.Json;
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

namespace KohiLink.Api.IntegrationTests;

public sealed class AuthorizationTests : IClassFixture<AuthorizationApplicationFactory>
{
    private readonly AuthorizationApplicationFactory _factory;

    public AuthorizationTests(AuthorizationApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CoordinatorEndpoint_CustomerAccessDeniedAndReturnsNoCoordinatorData()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/test/coordinator");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("coordinator data", body);
        Assert.Contains("Not authorised", body);
    }

    [Fact]
    public async Task DriverRouteEndpoint_CustomerAccessDeniedAndReturnsNoStopDetails()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Customer);

        var response = await client.GetAsync("/api/test/driver-route");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("stop details", body);
        Assert.Contains("Not authorised", body);
    }

    [Fact]
    public async Task CustomerBookingEndpoint_DriverAccessDeniedAndReturnsNoBookingDetails()
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, IdentityRoles.Driver);

        var response = await client.GetAsync("/api/test/customer-booking");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("booking details", body);
        Assert.Contains("Not authorised", body);
    }

    [Fact]
    public async Task ProtectedEndpoint_AnonymousRequestIsDenied()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/test/coordinator");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Not authorised", body);
    }

    [Fact]
    public async Task CoordinatorBootstrapEndpoint_AnonymousRequestIsNotFound()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/coordinator/bootstrap", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(IdentityRoles.Coordinator, "/api/test/coordinator", "coordinator data")]
    [InlineData(IdentityRoles.Driver, "/api/test/driver-route", "stop details")]
    [InlineData(IdentityRoles.Customer, "/api/test/customer-booking", "booking details")]
    public async Task ProtectedEndpoint_MatchingRoleAccessAllowed(
        string role,
        string path,
        string expectedData)
    {
        using var client = _factory.CreateClient();
        await SignInAsAsync(client, role);

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            expectedData,
            JsonSerializer.Deserialize<string>(await response.Content.ReadAsStringAsync()));
    }

    private static async Task SignInAsAsync(HttpClient client, string role)
    {
        var response = await client.PostAsync($"/test/sign-in/{role}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}

public sealed class AuthorizationApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=kohilink;Username=kohilink"
            }));
        builder.ConfigureTestServices(services =>
            services.AddSingleton<IStartupFilter, AuthorizationTestEndpointsStartupFilter>());
    }
}

internal sealed class AuthorizationTestEndpointsStartupFilter : IStartupFilter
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
                endpoints.MapGet("/api/test/coordinator", () => Results.Ok("coordinator data"))
                    .RequireAuthorization(IdentityPolicies.CoordinatorOnly);
                endpoints.MapGet("/api/test/driver-route", () => Results.Ok("stop details"))
                    .RequireAuthorization(IdentityPolicies.DriverOnly);
                endpoints.MapGet("/api/test/customer-booking", () => Results.Ok("booking details"))
                    .RequireAuthorization(IdentityPolicies.CustomerOnly);
            });
        };
}
