using KohiLink.Application.Accounts;

namespace KohiLink.Api.Endpoints;

public sealed record RegisterCustomerRequest(string Name, string Email, string PhoneNumber, string Password);

public static class CustomerRegistrationEndpoints
{
    public static IEndpointRouteBuilder MapCustomerRegistration(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/auth/register", async (
            RegisterCustomerRequest request,
            RegisterCustomerHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new RegisterCustomerCommand(request.Name, request.Email, request.PhoneNumber, request.Password),
                cancellationToken);

            if (!result.Succeeded)
            {
                var statusCode = result.IsConflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
                return Results.ValidationProblem(result.Errors, statusCode: statusCode);
            }

            return Results.StatusCode(StatusCodes.Status201Created);
        })
        .WithName("RegisterCustomer")
        .WithTags("Accounts");

        return endpoints;
    }
}
