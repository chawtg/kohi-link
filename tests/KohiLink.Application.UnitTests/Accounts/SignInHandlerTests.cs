using KohiLink.Application.Accounts;

namespace KohiLink.Application.UnitTests.Accounts;

public sealed class SignInHandlerTests
{
    [Theory]
    [InlineData("Customer")]
    [InlineData("Driver")]
    [InlineData("Coordinator")]
    public async Task HandleAsync_ValidCredentials_ReturnsAccountRole(string role)
    {
        var store = new RecordingSignInStore(SignInStoreResult.Success, role);
        var handler = new SignInHandler(store);

        var result = await handler.HandleAsync(
            new SignInCommand(" anna@example.com ", "password8"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(role, result.Role);
        Assert.Equal("anna@example.com", store.Command?.Email);
    }

    [Fact]
    public async Task HandleAsync_ValidTemporaryCredentials_RequiresPasswordChange()
    {
        var handler = new SignInHandler(
            new RecordingSignInStore(SignInStoreResult.PasswordChangeRequired, "Driver"));

        var result = await handler.HandleAsync(
            new SignInCommand("sam@example.com", "temp1234"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.True(result.MustChangePassword);
        Assert.Equal("Driver", result.Role);
    }

    [Fact]
    public async Task HandleAsync_InvalidCredentials_ReturnsGenericError()
    {
        var handler = new SignInHandler(
            new RecordingSignInStore(SignInStoreResult.InvalidCredentials));

        var result = await handler.HandleAsync(
            new SignInCommand("anna@example.com", "wrong-password"),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Email or password is incorrect", result.Errors[""][0]);
    }

    [Fact]
    public async Task HandleAsync_LockedOut_ReturnsGenericError()
    {
        var handler = new SignInHandler(
            new RecordingSignInStore(SignInStoreResult.LockedOut));

        var result = await handler.HandleAsync(
            new SignInCommand("anna@example.com", "password8"),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.True(result.IsLockedOut);
        Assert.Equal("Email or password is incorrect", result.Errors[""][0]);
    }

    [Fact]
    public async Task HandleAsync_MissingDetails_ReturnsGenericErrorWithoutCallingStore()
    {
        var store = new RecordingSignInStore(SignInStoreResult.Success, "Customer");
        var handler = new SignInHandler(store);

        var result = await handler.HandleAsync(
            new SignInCommand(string.Empty, string.Empty),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Null(store.Command);
    }

    private sealed class RecordingSignInStore(
        SignInStoreResult result,
        string? role = null) : ISignInStore
    {
        public SignInCommand? Command { get; private set; }

        public Task<SignInStoreResult> SignInAsync(
            SignInCommand command,
            CancellationToken cancellationToken)
        {
            Command = command;
            return Task.FromResult(result);
        }

        public Task<string?> GetRoleAsync(
            SignInCommand command,
            CancellationToken cancellationToken) =>
            Task.FromResult(role);
    }
}
