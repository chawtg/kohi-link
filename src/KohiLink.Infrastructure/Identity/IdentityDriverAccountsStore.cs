using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KohiLink.Infrastructure.Identity;

public sealed class IdentityDriverAccountsStore(
    UserManager<KohiLinkIdentityUser> userManager,
    KohiLinkIdentityDbContext dbContext) : IDriverAccountsStore
{
    public async Task<DriverAccountCreationStoreResult> CreateAsync(
        CreateDriverCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = new KohiLinkIdentityUser
        {
            UserName = command.Email,
            Email = command.Email,
            FullName = command.Name,
            MustChangePassword = true
        };

        try
        {
            var createResult = await userManager.CreateAsync(user, command.TemporaryPassword);
            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    return DriverAccountCreationStoreResult.EmailAlreadyInUse;
                }

                throw new InvalidOperationException(
                    $"Identity could not create the driver account: {string.Join(", ", createResult.Errors.Select(error => error.Code))}.");
            }

            var roleResult = await userManager.AddToRoleAsync(user, IdentityRoles.Driver);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Identity could not assign the Driver role: {string.Join(", ", roleResult.Errors.Select(error => error.Code))}.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            await transaction.CommitAsync(cancellationToken);
            return DriverAccountCreationStoreResult.Created;
        }
        catch (DbUpdateException exception) when (IsDuplicateEmail(exception))
        {
            return DriverAccountCreationStoreResult.EmailAlreadyInUse;
        }
    }

    public async Task<IReadOnlyList<DriverAccount>> ListAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var users = await userManager.GetUsersInRoleAsync(IdentityRoles.Driver);
        return users
            .Where(user => user.Email is not null)
            .OrderBy(user => user.FullName, StringComparer.OrdinalIgnoreCase)
            .Select(user => new DriverAccount(user.Id, user.FullName, user.Email!))
            .ToArray();
    }

    private static bool IsDuplicateEmail(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "EmailIndex" or "UserNameIndex"
        };
}
