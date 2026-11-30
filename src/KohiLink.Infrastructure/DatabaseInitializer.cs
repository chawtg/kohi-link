using KohiLink.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KohiLink.Infrastructure;

public static class DatabaseInitializer
{
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider serviceProvider,
        CancellationToken cancellationToken = default)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<KohiLinkIdentityDbContext>();
        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}
