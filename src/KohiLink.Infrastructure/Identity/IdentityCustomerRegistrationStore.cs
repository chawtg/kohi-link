using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KohiLink.Infrastructure.Identity;

public sealed class IdentityCustomerRegistrationStore(
    UserManager<KohiLinkIdentityUser> userManager,
    KohiLinkIdentityDbContext dbContext) : ICustomerRegistrationStore
{
    public async Task<CustomerRegistrationStoreResult> CreateAsync(
        RegisterCustomerCommand command,
        CancellationToken cancellationToken)
    {
        // The user and its Customer role must persist as one registration.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = new KohiLinkIdentityUser
        {
            UserName = command.Email,
            Email = command.Email,
            FullName = command.Name,
            PhoneNumber = command.PhoneNumber
        };

        try
        {
            var createResult = await userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    return CustomerRegistrationStoreResult.EmailAlreadyInUse;
                }

                throw new InvalidOperationException(
                    $"Identity could not create the customer account: {string.Join(", ", createResult.Errors.Select(error => error.Code))}.");
            }

            var roleResult = await userManager.AddToRoleAsync(user, IdentityRoles.Customer);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Identity could not assign the Customer role: {string.Join(", ", roleResult.Errors.Select(error => error.Code))}.");
            }

            await transaction.CommitAsync(cancellationToken);
            return CustomerRegistrationStoreResult.Created;
        }
        catch (DbUpdateException exception) when (IsDuplicateEmail(exception))
        {
            return CustomerRegistrationStoreResult.EmailAlreadyInUse;
        }
    }

    private static bool IsDuplicateEmail(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "EmailIndex" or "UserNameIndex"
        };
}
