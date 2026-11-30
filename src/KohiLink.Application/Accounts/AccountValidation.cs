using System.Net.Mail;

namespace KohiLink.Application.Accounts;

internal static class AccountValidation
{
    internal static bool IsValidEmail(string email) =>
        MailAddress.TryCreate(email, out var address)
        && string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase);
}
