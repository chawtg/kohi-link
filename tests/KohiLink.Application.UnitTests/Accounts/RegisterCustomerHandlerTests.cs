using KohiLink.Application.Accounts;

namespace KohiLink.Application.UnitTests.Accounts;

public sealed class RegisterCustomerHandlerTests
{
    [Fact]
    public async Task HandleAsync_ValidRegistration_CreatesCustomerWithTrimmedDetails()
    {
        var store = new RecordingCustomerRegistrationStore();
        var handler = new RegisterCustomerHandler(store);

        var result = await handler.HandleAsync(
            new RegisterCustomerCommand(" Anna Example ", " anna@example.com ", " +64210000000 ", "password8"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("Anna Example", store.Command?.Name);
        Assert.Equal("anna@example.com", store.Command?.Email);
        Assert.Equal("+64210000000", store.Command?.PhoneNumber);
    }

    [Fact]
    public async Task HandleAsync_EmailAlreadyInUse_ReturnsEmailFieldError()
    {
        var handler = new RegisterCustomerHandler(
            new RecordingCustomerRegistrationStore(CustomerRegistrationStoreResult.EmailAlreadyInUse));

        var result = await handler.HandleAsync(ValidCommand, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Email already in use.", result.Errors["email"][0]);
    }

    [Theory]
    [InlineData("short7", "Password must be at least 8 characters.")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345", "Password must be no more than 64 characters.")]
    public async Task HandleAsync_PasswordOutsideLengthBounds_ReturnsPasswordError(string password, string expectedMessage)
    {
        var store = new RecordingCustomerRegistrationStore();
        var handler = new RegisterCustomerHandler(store);

        var result = await handler.HandleAsync(ValidCommand with { Password = password }, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(expectedMessage, result.Errors["password"][0]);
        Assert.Null(store.Command);
    }

    [Fact]
    public async Task HandleAsync_InvalidEmail_ReturnsEmailErrorWithoutCreatingAccount()
    {
        var store = new RecordingCustomerRegistrationStore();
        var handler = new RegisterCustomerHandler(store);

        var result = await handler.HandleAsync(
            ValidCommand with { Email = "anna.example.com" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("email", result.Errors.Keys);
        Assert.Null(store.Command);
    }

    private static RegisterCustomerCommand ValidCommand =>
        new("Anna Example", "anna@example.com", "+64210000000", "password8");

    private sealed class RecordingCustomerRegistrationStore(
        CustomerRegistrationStoreResult result = CustomerRegistrationStoreResult.Created)
        : ICustomerRegistrationStore
    {
        public RegisterCustomerCommand? Command { get; private set; }

        public Task<CustomerRegistrationStoreResult> CreateAsync(
            RegisterCustomerCommand command,
            CancellationToken cancellationToken)
        {
            Command = command;
            return Task.FromResult(result);
        }
    }
}
