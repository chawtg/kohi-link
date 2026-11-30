using Microsoft.AspNetCore.Identity;

namespace KohiLink.Infrastructure.Identity;

public sealed class KohiLinkIdentityUser : IdentityUser
{
    public required string FullName { get; set; }

    public bool MustChangePassword { get; set; }
}
