using System.Net.Mail;

namespace KohiLink.Application.Accounts;

public sealed record RegisterCustomerCommand(string Name, string Email, string PhoneNumber, string Password);

public static class CustomerPasswordPolicy
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 64;
}

public enum CustomerRegistrationStoreResult
{
    Created,
    EmailAlreadyInUse
}

public sealed record RegisterCustomerResult(
    bool Succeeded,
    bool IsConflict,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public static RegisterCustomerResult Success() => new(true, false, new Dictionary<string, string[]>());

    public static RegisterCustomerResult Failure(
        IReadOnlyDictionary<string, string[]> errors,
        bool isConflict = false) =>
        new(false, isConflict, errors);
}

public interface ICustomerRegistrationStore
{
    Task<CustomerRegistrationStoreResult> CreateAsync(RegisterCustomerCommand command, CancellationToken cancellationToken);
}

public sealed class RegisterCustomerHandler(ICustomerRegistrationStore registrationStore)
{
    public async Task<RegisterCustomerResult> HandleAsync(
        RegisterCustomerCommand command,
        CancellationToken cancellationToken)
    {
        var name = command.Name?.Trim() ?? string.Empty;
        var email = command.Email?.Trim() ?? string.Empty;
        var phoneNumber = command.PhoneNumber?.Trim() ?? string.Empty;
        var password = command.Password ?? string.Empty;
        var errors = new Dictionary<string, string[]>();

        if (name.Length == 0)
        {
            errors["name"] = ["Name is required."];
        }

        if (!IsValidEmail(email))
        {
            errors["email"] = ["Enter a valid email address."];
        }

        if (phoneNumber.Length == 0)
        {
            errors["phoneNumber"] = ["Phone number is required."];
        }

        if (password.Length < CustomerPasswordPolicy.MinimumLength)
        {
            errors["password"] = [$"Password must be at least {CustomerPasswordPolicy.MinimumLength} characters."];
        }
        else if (password.Length > CustomerPasswordPolicy.MaximumLength)
        {
            errors["password"] = [$"Password must be no more than {CustomerPasswordPolicy.MaximumLength} characters."];
        }

        if (errors.Count > 0)
        {
            return RegisterCustomerResult.Failure(errors);
        }

        var normalizedCommand = command with
        {
            Name = name,
            Email = email,
            PhoneNumber = phoneNumber,
            Password = password
        };

        var storeResult = await registrationStore.CreateAsync(normalizedCommand, cancellationToken);
        return storeResult switch
        {
            CustomerRegistrationStoreResult.Created => RegisterCustomerResult.Success(),
            CustomerRegistrationStoreResult.EmailAlreadyInUse => RegisterCustomerResult.Failure(
                new Dictionary<string, string[]>
                {
                    ["email"] = ["Email already in use."]
                },
                isConflict: true),
            _ => throw new InvalidOperationException($"Unexpected registration store result: {storeResult}.")
        };
    }

    private static bool IsValidEmail(string email) =>
        MailAddress.TryCreate(email, out var address)
        && string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase);
}
