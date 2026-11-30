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

    [Fact]
    public async Task CreateAsync_DriverAccountRequiresPasswordChangeAndAppearsInDriverList()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        await EnsureDriverRoleExistsAsync(scope.ServiceProvider);
        var store = scope.ServiceProvider.GetRequiredService<IDriverAccountsStore>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();

        var result = await store.CreateAsync(
            new CreateDriverCommand("Sam Driver", "sam@example.com", "temp1234"),
            CancellationToken.None);
        var drivers = await store.ListAsync(CancellationToken.None);
        var user = await userManager.FindByEmailAsync("sam@example.com");

        Assert.Equal(DriverAccountCreationStoreResult.Created, result);
        Assert.NotNull(user);
        Assert.True(user.MustChangePassword);
        Assert.True(await userManager.IsInRoleAsync(user, IdentityRoles.Driver));
        Assert.Collection(drivers, driver =>
        {
            Assert.Equal("Sam Driver", driver.Name);
            Assert.Equal("sam@example.com", driver.Email);
        });
    }

    [Fact]
    public async Task CreateAsync_DriverEmailAlreadyUsedByCustomer_ReturnsDuplicate()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        await EnsureDriverRoleExistsAsync(scope.ServiceProvider);
        var customerStore = scope.ServiceProvider.GetRequiredService<ICustomerRegistrationStore>();
        var driverStore = scope.ServiceProvider.GetRequiredService<IDriverAccountsStore>();

        await customerStore.CreateAsync(
            new RegisterCustomerCommand("Sam Customer", "sam@example.com", "+64210000000", "password8"),
            CancellationToken.None);
        var result = await driverStore.CreateAsync(
            new CreateDriverCommand("Sam Driver", "sam@example.com", "temp1234"),
            CancellationToken.None);

        Assert.Equal(DriverAccountCreationStoreResult.EmailAlreadyInUse, result);
    }

    [Fact]
    public async Task BootstrapAsync_ValidDetails_CreatesHashedCoordinatorAccount()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        var bootstrapper = scope.ServiceProvider.GetRequiredService<IdentityCoordinatorBootstrapper>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();

        var result = await bootstrapper.BootstrapAsync(
            "  Alex Coordinator  ",
            " alex@example.com ",
            "correct horse battery staple",
            CancellationToken.None);
        var user = await userManager.FindByEmailAsync("alex@example.com");

        Assert.Equal(CoordinatorBootstrapStatus.Created, result.Status);
        Assert.NotNull(user);
        Assert.NotEqual("correct horse battery staple", user.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            userManager.PasswordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash!,
                "correct horse battery staple"));
        Assert.True(await userManager.IsInRoleAsync(user, IdentityRoles.Coordinator));
        Assert.Equal("Alex Coordinator", user.FullName);
        Assert.False(user.MustChangePassword);
    }

    [Fact]
    public async Task BootstrapAsync_CoordinatorAlreadyExists_RefusesAnotherAccount()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        var bootstrapper = scope.ServiceProvider.GetRequiredService<IdentityCoordinatorBootstrapper>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();

        var firstResult = await bootstrapper.BootstrapAsync(
            "Alex Coordinator",
            "alex@example.com",
            "correct horse battery staple",
            CancellationToken.None);
        var secondResult = await bootstrapper.BootstrapAsync(
            " ",
            "not-an-email",
            string.Empty,
            CancellationToken.None);
        var users = await userManager.Users.CountAsync();

        Assert.Equal(CoordinatorBootstrapStatus.Created, firstResult.Status);
        Assert.Equal(CoordinatorBootstrapStatus.AlreadyComplete, secondResult.Status);
        Assert.Contains("already complete", secondResult.Errors[0], StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, users);
    }

    [Fact]
    public async Task BootstrapAsync_InvalidDetails_ReturnsValidationErrorsWithoutCreatingAccount()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        var bootstrapper = scope.ServiceProvider.GetRequiredService<IdentityCoordinatorBootstrapper>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();
        const string password = "short";

        var result = await bootstrapper.BootstrapAsync(
            " ",
            "not-an-email",
            password,
            CancellationToken.None);
        var users = await userManager.Users.CountAsync();

        Assert.Equal(CoordinatorBootstrapStatus.InvalidInput, result.Status);
        Assert.Equal(3, result.Errors.Count);
        Assert.Equal(0, users);
        Assert.DoesNotContain(password, string.Join(" ", result.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BootstrapAsync_ConcurrentAttempts_CreateOnlyOneCoordinator()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        var firstAttempt = BootstrapInNewScopeAsync(fixture.Services, "first@example.com");
        var secondAttempt = BootstrapInNewScopeAsync(fixture.Services, "second@example.com");

        var results = await Task.WhenAll(firstAttempt, secondAttempt);

        Assert.Single(results, result => result.Status == CoordinatorBootstrapStatus.Created);
        Assert.Single(results, result => result.Status == CoordinatorBootstrapStatus.AlreadyComplete);
        using var scope = fixture.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();
        Assert.Single(await userManager.GetUsersInRoleAsync(IdentityRoles.Coordinator));
    }

    [Fact]
    public async Task SignInAndChangePassword_FirstSignInRequiresNewPasswordBeforeCreatingSession()
    {
        await using var fixture = await IdentityStoreFixture.CreateAsync();
        using var scope = fixture.Services.CreateScope();
        await EnsureDriverRoleExistsAsync(scope.ServiceProvider);
        var driverStore = scope.ServiceProvider.GetRequiredService<IDriverAccountsStore>();
        var signInStore = scope.ServiceProvider.GetRequiredService<ISignInStore>();
        var passwordChangeStore = scope.ServiceProvider.GetRequiredService<ITemporaryPasswordChangeStore>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<KohiLinkIdentityUser>>();
        const string email = "sam@example.com";
        const string temporaryPassword = "temp1234";
        const string newPassword = "new-pass-123";
        await driverStore.CreateAsync(
            new CreateDriverCommand("Sam Driver", email, temporaryPassword),
            CancellationToken.None);

        var firstSignIn = await signInStore.SignInAsync(
            new SignInCommand(email, temporaryPassword),
            CancellationToken.None);
        var changeResult = await passwordChangeStore.ChangeAsync(
            new ChangeTemporaryPasswordCommand(email, temporaryPassword, newPassword),
            CancellationToken.None);
        var user = await userManager.FindByEmailAsync(email);

        Assert.Equal(SignInStoreResult.PasswordChangeRequired, firstSignIn);
        Assert.Equal(TemporaryPasswordChangeStoreResult.Changed, changeResult);
        Assert.NotNull(user);
        Assert.False(user.MustChangePassword);
        Assert.True(await userManager.CheckPasswordAsync(user, newPassword));
    }

    private static async Task EnsureDriverRoleExistsAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(IdentityRoles.Driver))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(IdentityRoles.Driver));
            Assert.True(result.Succeeded);
        }
    }

    private static async Task<CoordinatorBootstrapResult> BootstrapInNewScopeAsync(
        IServiceProvider services,
        string email)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<IdentityCoordinatorBootstrapper>()
            .BootstrapAsync(
                "Alex Coordinator",
                email,
                "correct horse battery staple",
                CancellationToken.None);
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

            await provider.MigrateDatabaseAsync();

            return new IdentityStoreFixture(database, provider);
        }

        public async ValueTask DisposeAsync()
        {
            await Services.DisposeAsync();
            await _database.DisposeAsync();
        }
    }
}
