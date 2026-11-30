namespace KohiLink.Application.Accounts;

public sealed record ChangeTemporaryPasswordCommand(
    string Email,
    string TemporaryPassword,
    string NewPassword);

public enum TemporaryPasswordChangeStoreResult
{
    Changed,
    InvalidCredentials,
    NewPasswordRejected
}

public interface ITemporaryPasswordChangeStore
{
    Task<TemporaryPasswordChangeStoreResult> ChangeAsync(
        ChangeTemporaryPasswordCommand command,
        CancellationToken cancellationToken);
}

public sealed record ChangeTemporaryPasswordResult(
    bool Succeeded,
    bool IsInvalidCredentials,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static ChangeTemporaryPasswordResult Success() =>
        new(true, false, new Dictionary<string, string[]>());

    public static ChangeTemporaryPasswordResult InvalidCredentials() =>
        new(false, true, new Dictionary<string, string[]>());

    public static ChangeTemporaryPasswordResult Failure(IReadOnlyDictionary<string, string[]> errors) =>
        new(false, false, errors);
}

public sealed class ChangeTemporaryPasswordHandler(
    ITemporaryPasswordChangeStore passwordChangeStore)
{
    private const int MinimumPasswordLength = 8;
    private const int MaximumPasswordLength = 64;

    public async Task<ChangeTemporaryPasswordResult> HandleAsync(
        ChangeTemporaryPasswordCommand command,
        CancellationToken cancellationToken)
    {
        var email = command.Email?.Trim() ?? string.Empty;
        var temporaryPassword = command.TemporaryPassword ?? string.Empty;
        var newPassword = command.NewPassword ?? string.Empty;
        var errors = new Dictionary<string, string[]>();

        if (!AccountValidation.IsValidEmail(email) || temporaryPassword.Length == 0)
        {
            return ChangeTemporaryPasswordResult.InvalidCredentials();
        }

        if (newPassword.Length < MinimumPasswordLength)
        {
            errors["newPassword"] = [$"Password must be at least {MinimumPasswordLength} characters."];
        }
        else if (newPassword.Length > MaximumPasswordLength)
        {
            errors["newPassword"] = [$"Password must be no more than {MaximumPasswordLength} characters."];
        }
        else if (string.Equals(newPassword, temporaryPassword, StringComparison.Ordinal))
        {
            errors["newPassword"] = ["New password must be different from the temporary password."];
        }

        if (errors.Count > 0)
        {
            return ChangeTemporaryPasswordResult.Failure(errors);
        }

        var normalizedCommand = command with
        {
            Email = email,
            TemporaryPassword = temporaryPassword,
            NewPassword = newPassword
        };

        return await passwordChangeStore.ChangeAsync(normalizedCommand, cancellationToken) switch
        {
            TemporaryPasswordChangeStoreResult.Changed => ChangeTemporaryPasswordResult.Success(),
            TemporaryPasswordChangeStoreResult.InvalidCredentials =>
                ChangeTemporaryPasswordResult.InvalidCredentials(),
            TemporaryPasswordChangeStoreResult.NewPasswordRejected =>
                ChangeTemporaryPasswordResult.Failure(
                    new Dictionary<string, string[]>
                    {
                        ["newPassword"] = ["Choose a different password."]
                    }),
            var result => throw new InvalidOperationException(
                $"Unexpected temporary password change result: {result}.")
        };
    }

}
