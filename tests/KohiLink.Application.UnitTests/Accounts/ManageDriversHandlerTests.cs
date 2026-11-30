using KohiLink.Application.Accounts;

namespace KohiLink.Application.UnitTests.Accounts;

public sealed class ManageDriversHandlerTests
{
    [Fact]
    public async Task HandleAsync_ValidDriver_CreatesAccountWithNormalizedDetails()
    {
        var store = new RecordingDriverAccountsStore();
        var handler = new CreateDriverHandler(store);

        var result = await handler.HandleAsync(
            new CreateDriverCommand(" Sam Driver ", " sam@example.com ", "temp1234"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("Sam Driver", store.Command?.Name);
        Assert.Equal("sam@example.com", store.Command?.Email);
        Assert.Equal("temp1234", store.Command?.TemporaryPassword);
    }

    [Fact]
    public async Task HandleAsync_EmailAlreadyInUse_ReturnsConflictOnEmail()
    {
        var handler = new CreateDriverHandler(
            new RecordingDriverAccountsStore(DriverAccountCreationStoreResult.EmailAlreadyInUse));

        var result = await handler.HandleAsync(ValidCommand, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.True(result.IsConflict);
        Assert.Equal("Email already in use.", result.Errors["email"][0]);
    }

    [Fact]
    public async Task HandleAsync_MissingNameAndEmail_ReturnsFieldErrorsWithoutCreatingAccount()
    {
        var store = new RecordingDriverAccountsStore();
        var handler = new CreateDriverHandler(store);

        var result = await handler.HandleAsync(
            ValidCommand with { Name = " ", Email = "" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("name", result.Errors.Keys);
        Assert.Contains("email", result.Errors.Keys);
        Assert.Null(store.Command);
    }

    [Theory]
    [InlineData("short7")]
    [InlineData("toolong89")]
    public async Task HandleAsync_PasswordNotExactlyEightCharacters_ReturnsError(string password)
    {
        var store = new RecordingDriverAccountsStore();
        var handler = new CreateDriverHandler(store);

        var result = await handler.HandleAsync(
            ValidCommand with { TemporaryPassword = password },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("temporaryPassword", result.Errors.Keys);
        Assert.Null(store.Command);
    }

    private static CreateDriverCommand ValidCommand => new("Sam Driver", "sam@example.com", "temp1234");

    private sealed class RecordingDriverAccountsStore(
        DriverAccountCreationStoreResult result = DriverAccountCreationStoreResult.Created)
        : IDriverAccountsStore
    {
        public CreateDriverCommand? Command { get; private set; }

        public Task<DriverAccountCreationStoreResult> CreateAsync(
            CreateDriverCommand command,
            CancellationToken cancellationToken)
        {
            Command = command;
            return Task.FromResult(result);
        }

        public Task<IReadOnlyList<DriverAccount>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DriverAccount>>([]);
    }
}
