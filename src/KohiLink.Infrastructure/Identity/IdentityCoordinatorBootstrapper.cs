using System.Net.Mail;
using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KohiLink.Infrastructure.Identity;

public enum CoordinatorBootstrapStatus
{
    Created,
    AlreadyComplete,
    InvalidInput
}

public sealed record CoordinatorBootstrapResult(
    CoordinatorBootstrapStatus Status,
    IReadOnlyList<string> Errors);

public sealed class IdentityCoordinatorBootstrapper(
    UserManager<KohiLinkIdentityUser> userManager,
    RoleManager<IdentityRole> roleManager,
    KohiLinkIdentityDbContext dbContext)
{
    private const string CoordinatorBootstrapLockSql =
        "SELECT pg_advisory_xact_lock(1263093833, 26)";
    private const int MaximumNameLength = 256;
    private const int MaximumEmailLength = 256;

    public async Task<CoordinatorBootstrapResult> BootstrapAsync(
        string name,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlRawAsync(
            CoordinatorBootstrapLockSql,
            cancellationToken);

        if ((await userManager.GetUsersInRoleAsync(IdentityRoles.Coordinator)).Count > 0)
        {
            return new CoordinatorBootstrapResult(
                CoordinatorBootstrapStatus.AlreadyComplete,
                ["Coordinator bootstrap is already complete."]);
        }

        var normalizedName = name.Trim();
        var normalizedEmail = email.Trim();
        var errors = Validate(normalizedName, normalizedEmail, password);
        if (errors.Count > 0)
        {
            return new CoordinatorBootstrapResult(CoordinatorBootstrapStatus.InvalidInput, errors);
        }

        if (!await roleManager.RoleExistsAsync(IdentityRoles.Coordinator))
        {
            throw new InvalidOperationException("The Coordinator role has not been initialized.");
        }

        var user = new KohiLinkIdentityUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            FullName = normalizedName
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            return new CoordinatorBootstrapResult(
                CoordinatorBootstrapStatus.InvalidInput,
                MapIdentityErrors(createResult.Errors));
        }

        var roleResult = await userManager.AddToRoleAsync(user, IdentityRoles.Coordinator);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not assign the Coordinator role ({string.Join(", ", roleResult.Errors.Select(error => error.Code))}).");
        }

        await transaction.CommitAsync(cancellationToken);
        return new CoordinatorBootstrapResult(CoordinatorBootstrapStatus.Created, []);
    }

    private static List<string> Validate(string name, string email, string password)
    {
        var errors = new List<string>();
        if (name.Length == 0)
        {
            errors.Add("Name is required.");
        }
        else if (name.Length > MaximumNameLength)
        {
            errors.Add($"Name must be no more than {MaximumNameLength} characters.");
        }

        if (email.Length > MaximumEmailLength
            || !MailAddress.TryCreate(email, out var address)
            || !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Enter a valid email address of no more than 256 characters.");
        }

        if (password.Length < CustomerPasswordPolicy.MinimumLength)
        {
            errors.Add($"Password must be at least {CustomerPasswordPolicy.MinimumLength} characters.");
        }
        else if (password.Length > CustomerPasswordPolicy.MaximumLength)
        {
            errors.Add($"Password must be no more than {CustomerPasswordPolicy.MaximumLength} characters.");
        }

        return errors;
    }

    private static IReadOnlyList<string> MapIdentityErrors(IEnumerable<IdentityError> errors) =>
        errors.Select(error => error.Code switch
            {
                "DuplicateEmail" or "DuplicateUserName" => "Email address is already in use.",
                "InvalidEmail" or "InvalidUserName" => "Enter a valid email address.",
                _ when error.Code.StartsWith("Password", StringComparison.Ordinal) =>
                    "Password does not meet the configured password policy.",
                _ => "Account details were rejected by the identity policy."
            })
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}
