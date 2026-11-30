using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Identity;

namespace KohiLink.Infrastructure.Identity;

public sealed class IdentitySignInStore(
    UserManager<KohiLinkIdentityUser> userManager,
    SignInManager<KohiLinkIdentityUser> signInManager) : ISignInStore
{
    public async Task<SignInStoreResult> SignInAsync(
        SignInCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByEmailAsync(command.Email);
        if (user is null)
        {
            return SignInStoreResult.InvalidCredentials;
        }

        if (user.MustChangePassword)
        {
            var temporaryPasswordResult = await signInManager.CheckPasswordSignInAsync(
                user,
                command.Password,
                lockoutOnFailure: true);
            if (temporaryPasswordResult.Succeeded)
            {
                return SignInStoreResult.PasswordChangeRequired;
            }

            return temporaryPasswordResult.IsLockedOut
                ? SignInStoreResult.LockedOut
                : SignInStoreResult.InvalidCredentials;
        }

        var signInResult = await signInManager.PasswordSignInAsync(
            user,
            command.Password,
            isPersistent: true,
            lockoutOnFailure: true);

        if (signInResult.Succeeded)
        {
            return SignInStoreResult.Success;
        }

        return signInResult.IsLockedOut
            ? SignInStoreResult.LockedOut
            : SignInStoreResult.InvalidCredentials;
    }

    public async Task<string?> GetRoleAsync(
        SignInCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByEmailAsync(command.Email);
        if (user is null)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        return roles.Count == 1 ? roles[0] : null;
    }
}
