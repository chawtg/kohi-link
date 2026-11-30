using KohiLink.Application.Accounts;
using KohiLink.Infrastructure;
using KohiLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace KohiLink.Infrastructure.UnitTests.Identity;

public sealed class IdentityCustomerRegistrationStoreTests
{
    [Fact]
    public async Task CreateAsync_ValidRegistration_StoresPasswordHashAndCustomerRole()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ICustomerRegistrationStore>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();

        var result = await store.CreateAsync(
            new RegisterCustomerCommand("Anna Example", "anna@example.com", "+64210000000", "password8"),
            CancellationToken.None);
        var user = await userManager.FindByEmailAsync("anna@example.com");

        Assert.Equal(CustomerRegistrationStoreResult.Created, result);
        Assert.NotNull(user);
        Assert.NotEqual("password8", user.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            userManager.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash!, "password8"));
        Assert.True(await userManager.IsInRoleAsync(user, IdentityRoles.Customer));
        Assert.Equal("Anna Example", user.FullName);
        Assert.Equal("+64210000000", user.PhoneNumber);
    }

    [Fact]
    public async Task CreateAsync_ExistingEmail_ReturnsDuplicateWithoutAddingAnotherAccount()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ICustomerRegistrationStore>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();
        var command = new RegisterCustomerCommand("Anna Example", "anna@example.com", "+64210000000", "password8");

        var firstResult = await store.CreateAsync(command, CancellationToken.None);
        var duplicateResult = await store.CreateAsync(command with { Name = "Another Name" }, CancellationToken.None);
        var users = await userManager.Users.CountAsync();

        Assert.Equal(CustomerRegistrationStoreResult.Created, firstResult);
        Assert.Equal(CustomerRegistrationStoreResult.EmailAlreadyInUse, duplicateResult);
        Assert.Equal(1, users);
    }

    private sealed class IdentityStoreFixture : IAsyncDisposable
    {
        private readonly PostgreSqlContainer _database;

        private IdentityStoreFixture(PostgreSqlContainer database, ServiceProvider services)
        {
            _database = database;
            Services = services;
        }

        public ServiceProvider Services { get; }

        public static async Task<IdentityStoreFixture> CreateAsync()
        {
            var database = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await database.StartAsync();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<KohiLinkIdentityDbContext>(options =>
                options.UseNpgsql(database.GetConnectionString()));
            services.AddCustomerIdentity();
            var provider = services.BuildServiceProvider();

            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<KohiLinkIdentityDbContext>()
                .Database.MigrateAsync();

            return new IdentityStoreFixture(database, provider);
        }

        public async ValueTask DisposeAsync()
        {
            await Services.DisposeAsync();
            await _database.DisposeAsync();
        }
    }
}
