using KohiLink.Application.Accounts;

namespace KohiLink.Application.UnitTests.Accounts;

public sealed class ChangeTemporaryPasswordHandlerTests
{
    [Fact]
    public async Task HandleAsync_ValidPasswordChange_UsesNormalizedEmail()
    {
        var store = new RecordingPasswordChangeStore();
        var handler = new ChangeTemporaryPasswordHandler(store);

        var result = await handler.HandleAsync(
            new ChangeTemporaryPasswordCommand(" sam@example.com ", "temp1234", "new-pass-123"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("sam@example.com", store.Command?.Email);
    }

    [Fact]
    public async Task HandleAsync_InvalidTemporaryPassword_ReturnsAuthenticationError()
    {
        var store = new RecordingPasswordChangeStore(
            TemporaryPasswordChangeStoreResult.InvalidCredentials);
        var handler = new ChangeTemporaryPasswordHandler(store);

        var result = await handler.HandleAsync(ValidCommand, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.True(result.IsInvalidCredentials);
    }

    [Fact]
    public async Task HandleAsync_ShortNewPassword_ReturnsValidationErrorWithoutChangingPassword()
    {
        var store = new RecordingPasswordChangeStore();
        var handler = new ChangeTemporaryPasswordHandler(store);

        var result = await handler.HandleAsync(
            ValidCommand with { NewPassword = "short7" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("newPassword", result.Errors.Keys);
        Assert.Null(store.Command);
    }

    [Fact]
    public async Task HandleAsync_NewPasswordMatchesTemporaryPassword_ReturnsValidationError()
    {
        var store = new RecordingPasswordChangeStore();
        var handler = new ChangeTemporaryPasswordHandler(store);

        var result = await handler.HandleAsync(
            ValidCommand with { NewPassword = "temp1234" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("newPassword", result.Errors.Keys);
        Assert.Null(store.Command);
    }

    private static ChangeTemporaryPasswordCommand ValidCommand =>
        new("sam@example.com", "temp1234", "new-pass-123");

    private sealed class RecordingPasswordChangeStore(
        TemporaryPasswordChangeStoreResult result = TemporaryPasswordChangeStoreResult.Changed)
        : ITemporaryPasswordChangeStore
    {
        public ChangeTemporaryPasswordCommand? Command { get; private set; }

        public Task<TemporaryPasswordChangeStoreResult> ChangeAsync(
            ChangeTemporaryPasswordCommand command,
            CancellationToken cancellationToken)
        {
            Command = command;
            return Task.FromResult(result);
        }
    }
}
