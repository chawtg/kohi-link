namespace KohiLink.Application.Accounts;

public sealed record CreateDriverCommand(string Name, string Email, string TemporaryPassword);

public sealed record DriverAccount(string Id, string Name, string Email);

public enum DriverAccountCreationStoreResult
{
    Created,
    EmailAlreadyInUse
}

public interface IDriverAccountsStore
{
    Task<DriverAccountCreationStoreResult> CreateAsync(
        CreateDriverCommand command,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DriverAccount>> ListAsync(CancellationToken cancellationToken);
}

public sealed record CreateDriverResult(
    bool Succeeded,
    bool IsConflict,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static CreateDriverResult Success() =>
        new(true, false, new Dictionary<string, string[]>());

    public static CreateDriverResult Failure(
        IReadOnlyDictionary<string, string[]> errors,
        bool isConflict = false) =>
        new(false, isConflict, errors);
}

public sealed class CreateDriverHandler(IDriverAccountsStore driverAccountsStore)
{
    public const int TemporaryPasswordLength = 8;

    public async Task<CreateDriverResult> HandleAsync(
        CreateDriverCommand command,
        CancellationToken cancellationToken)
    {
        var name = command.Name?.Trim() ?? string.Empty;
        var email = command.Email?.Trim() ?? string.Empty;
        var temporaryPassword = command.TemporaryPassword ?? string.Empty;
        var errors = new Dictionary<string, string[]>();

        if (name.Length == 0)
        {
            errors["name"] = ["Name is required."];
        }

        if (!AccountValidation.IsValidEmail(email))
        {
            errors["email"] = ["Enter a valid email address."];
        }

        if (temporaryPassword.Length != TemporaryPasswordLength)
        {
            errors["temporaryPassword"] = ["Temporary password must be exactly 8 characters."];
        }

        if (errors.Count > 0)
        {
            return CreateDriverResult.Failure(errors);
        }

        var normalizedCommand = command with
        {
            Name = name,
            Email = email,
            TemporaryPassword = temporaryPassword
        };

        return await driverAccountsStore.CreateAsync(normalizedCommand, cancellationToken) switch
        {
            DriverAccountCreationStoreResult.Created => CreateDriverResult.Success(),
            DriverAccountCreationStoreResult.EmailAlreadyInUse => CreateDriverResult.Failure(
                new Dictionary<string, string[]>
                {
                    ["email"] = ["Email already in use."]
                },
                isConflict: true),
            var result => throw new InvalidOperationException(
                $"Unexpected driver account creation result: {result}.")
        };
    }

}

public sealed class ListDriversHandler(IDriverAccountsStore driverAccountsStore)
{
    public Task<IReadOnlyList<DriverAccount>> HandleAsync(CancellationToken cancellationToken) =>
        driverAccountsStore.ListAsync(cancellationToken);
}
