using KohiLink.Infrastructure;
using KohiLink.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

if (args.Length != 0)
{
    Console.Error.WriteLine("This command accepts no arguments. Account details are entered interactively.");
    return 2;
}

var configuration = new ConfigurationBuilder()
    .AddEnvironmentVariables()
    .Build();
if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
{
    Console.Error.WriteLine(
        "Database connection string is not configured. Set ConnectionStrings__Default using your deployment secret manager, then run this command again.");
    return 2;
}

if (Console.IsInputRedirected || Console.IsOutputRedirected)
{
    Console.Error.WriteLine("Run this command in an interactive terminal so the password can be entered securely.");
    return 2;
}

var services = new ServiceCollection();
services.AddLogging(logging => logging.ClearProviders());
services.AddKohiLinkInfrastructure(configuration);

await using var serviceProvider = services.BuildServiceProvider();
await serviceProvider.MigrateDatabaseAsync();

Console.Write("Coordinator full name: ");
var name = Console.ReadLine() ?? string.Empty;
Console.Write("Coordinator email: ");
var email = Console.ReadLine() ?? string.Empty;
var password = ReadPassword("Coordinator password: ");
var confirmation = ReadPassword("Confirm password: ");
if (!string.Equals(password, confirmation, StringComparison.Ordinal))
{
    Console.Error.WriteLine("Passwords do not match. No account was created.");
    return 2;
}

await using var scope = serviceProvider.CreateAsyncScope();
var bootstrapper = scope.ServiceProvider.GetRequiredService<IdentityCoordinatorBootstrapper>();
var result = await bootstrapper.BootstrapAsync(name, email, password, CancellationToken.None);
switch (result.Status)
{
    case CoordinatorBootstrapStatus.Created:
        Console.WriteLine("Coordinator account created.");
        return 0;
    case CoordinatorBootstrapStatus.AlreadyComplete:
        Console.Error.WriteLine("Coordinator bootstrap is already complete.");
        return 1;
    case CoordinatorBootstrapStatus.InvalidInput:
        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine(error);
        }

        Console.Error.WriteLine("No account was created.");
        return 2;
    default:
        throw new InvalidOperationException($"Unexpected bootstrap status: {result.Status}.");
}

static string ReadPassword(string prompt)
{
    Console.Write(prompt);
    var characters = new List<char>();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return new string(characters.ToArray());
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (characters.Count > 0)
            {
                characters.RemoveAt(characters.Count - 1);
            }

            continue;
        }

        if (!char.IsControl(key.KeyChar))
        {
            characters.Add(key.KeyChar);
        }
    }
}
