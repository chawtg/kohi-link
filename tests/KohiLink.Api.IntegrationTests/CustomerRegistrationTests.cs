using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KohiLink.Api.IntegrationTests;

public sealed class CustomerRegistrationTests : IClassFixture<CustomerRegistrationApplicationFactory>
{
    private readonly CustomerRegistrationApplicationFactory _factory;

    public CustomerRegistrationTests(CustomerRegistrationApplicationFactory factory)
    {
        _factory = factory;
        _factory.Store.Result = CustomerRegistrationStoreResult.Created;
        _factory.Store.Command = null;
    }

    [Fact]
    public async Task Register_ValidDetails_CreatesCustomerAccount()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", ValidRequest);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("anna@example.com", _factory.Store.Command?.Email);
    }

    [Fact]
    public async Task Register_DuplicateEmail_ReturnsConflictAndEmailError()
    {
        _factory.Store.Result = CustomerRegistrationStoreResult.EmailAlreadyInUse;
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", ValidRequest);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Email already in use.", body);
    }

    [Fact]
    public async Task Register_ShortPassword_ReturnsPasswordValidationProblem()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            ValidRequest with { Password = "short7" });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "Password must be at least 8 characters.",
            body.RootElement.GetProperty("errors").GetProperty("password")[0].GetString());
    }

    [Fact]
    public async Task Register_InvalidEmail_ReturnsEmailValidationProblem()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            ValidRequest with { Email = "anna.example.com" });
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("email", out _));
    }

    [Fact]
    public async Task ProtectedApi_AnonymousRequest_ReturnsNotAuthorisedProblem()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/auth/me");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Not authorised", body.RootElement.GetProperty("title").GetString());
    }

    private static RegisterCustomerRequest ValidRequest =>
        new("Anna Example", "anna@example.com", "+64210000000", "password8");

    public sealed record RegisterCustomerRequest(string Name, string Email, string PhoneNumber, string Password);
}

public sealed class CustomerRegistrationApplicationFactory : WebApplicationFactory<Program>
{
    public RecordingCustomerRegistrationStore Store { get; } = new();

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
            services.RemoveAll<ICustomerRegistrationStore>();
            services.AddSingleton<ICustomerRegistrationStore>(Store);
        });
    }
}

public sealed class RecordingCustomerRegistrationStore : ICustomerRegistrationStore
{
    public CustomerRegistrationStoreResult Result { get; set; }
    public RegisterCustomerCommand? Command { get; set; }

    public Task<CustomerRegistrationStoreResult> CreateAsync(
        RegisterCustomerCommand command,
        CancellationToken cancellationToken)
    {
        Command = command;
        return Task.FromResult(Result);
    }
}
