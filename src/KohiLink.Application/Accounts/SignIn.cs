namespace KohiLink.Application.Accounts;

public sealed record SignInCommand(string Email, string Password);

public enum SignInStoreResult
{
    Success,
    PasswordChangeRequired,
    InvalidCredentials,
    LockedOut
}

public sealed record SignInResult(
    bool Succeeded,
    bool IsLockedOut,
    string? Role,
    bool MustChangePassword,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static SignInResult Success(string role) =>
        new(true, false, role, false, new Dictionary<string, string[]>());

    public static SignInResult PasswordChangeRequired(string role) =>
        new(true, false, role, true, new Dictionary<string, string[]>());

    public static SignInResult InvalidCredentials() =>
        new(false, false, null, false, new Dictionary<string, string[]>
        {
            [""] = ["Email or password is incorrect"]
        });

    public static SignInResult LockedOut() =>
        new(false, true, null, false, new Dictionary<string, string[]>
        {
            [""] = ["Email or password is incorrect"]
        });
}

public interface ISignInStore
{
    Task<SignInStoreResult> SignInAsync(
        SignInCommand command,
        CancellationToken cancellationToken);

    Task<string?> GetRoleAsync(
        SignInCommand command,
        CancellationToken cancellationToken);
}

public sealed class SignInHandler(ISignInStore signInStore)
{
    public async Task<SignInResult> HandleAsync(
        SignInCommand command,
        CancellationToken cancellationToken)
    {
        var email = command.Email?.Trim() ?? string.Empty;
        var password = command.Password ?? string.Empty;

        if (email.Length == 0 || password.Length == 0)
        {
            return SignInResult.InvalidCredentials();
        }

        var storeResult = await signInStore.SignInAsync(
            command with { Email = email },
            cancellationToken);

        return storeResult switch
        {
            SignInStoreResult.Success => SignInResult.Success(
                await signInStore.GetRoleAsync(command with { Email = email }, cancellationToken)
                ?? throw new InvalidOperationException("A signed-in account must have exactly one role.")),
            SignInStoreResult.PasswordChangeRequired => SignInResult.PasswordChangeRequired(
                await signInStore.GetRoleAsync(command with { Email = email }, cancellationToken)
                ?? throw new InvalidOperationException("A signed-in account must have exactly one role.")),
            SignInStoreResult.InvalidCredentials => SignInResult.InvalidCredentials(),
            SignInStoreResult.LockedOut => SignInResult.LockedOut(),
            _ => throw new InvalidOperationException($"Unexpected sign-in store result: {storeResult}.")
        };
    }
}
