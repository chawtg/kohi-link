using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KohiLink.Infrastructure.Identity;

public sealed class IdentityTemporaryPasswordChangeStore(
    UserManager<KohiLinkIdentityUser> userManager,
    SignInManager<KohiLinkIdentityUser> signInManager,
    KohiLinkIdentityDbContext dbContext) : ITemporaryPasswordChangeStore
{
    public async Task<TemporaryPasswordChangeStoreResult> ChangeAsync(
        ChangeTemporaryPasswordCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = await userManager.FindByEmailAsync(command.Email);
        if (user is null || !user.MustChangePassword)
        {
            await transaction.CommitAsync(cancellationToken);
            return TemporaryPasswordChangeStoreResult.InvalidCredentials;
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user,
            command.TemporaryPassword,
            lockoutOnFailure: true);
        if (!signInResult.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
            return TemporaryPasswordChangeStoreResult.InvalidCredentials;
        }

        var changeResult = await userManager.ChangePasswordAsync(
            user,
            command.TemporaryPassword,
            command.NewPassword);
        if (!changeResult.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
            return TemporaryPasswordChangeStoreResult.NewPasswordRejected;
        }

        user.MustChangePassword = false;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity could not finish the required password change: {string.Join(", ", updateResult.Errors.Select(error => error.Code))}.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(cancellationToken);
        return TemporaryPasswordChangeStoreResult.Changed;
    }
}
