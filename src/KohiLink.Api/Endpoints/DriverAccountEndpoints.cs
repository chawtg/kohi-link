using KohiLink.Application.Accounts;
using KohiLink.Infrastructure.Identity;

namespace KohiLink.Api.Endpoints;

public sealed record CreateDriverRequest(string Name, string Email, string TemporaryPassword);

public static class DriverAccountEndpoints
{
    public static IEndpointRouteBuilder MapDriverAccounts(this IEndpointRouteBuilder endpoints)
    {
        var drivers = endpoints.MapGroup("/api/coordinator/drivers")
            .RequireAuthorization(IdentityPolicies.CoordinatorOnly)
            .WithTags("Coordinator accounts");

        drivers.MapGet("/", async (
            ListDriversHandler handler,
            CancellationToken cancellationToken) =>
        {
            var accounts = await handler.HandleAsync(cancellationToken);
            return Results.Ok(accounts);
        })
        .WithName("ListDrivers");

        drivers.MapPost("/", async (
            CreateDriverRequest request,
            CreateDriverHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new CreateDriverCommand(request.Name, request.Email, request.TemporaryPassword),
                cancellationToken);

            if (!result.Succeeded)
            {
                var statusCode = result.IsConflict
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest;
                return Results.ValidationProblem(result.Errors, statusCode: statusCode);
            }

            return Results.Created("/api/coordinator/drivers", null);
        })
        .WithName("CreateDriver");

        return endpoints;
    }
}
