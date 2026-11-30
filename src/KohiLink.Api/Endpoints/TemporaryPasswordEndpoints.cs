using KohiLink.Application.Accounts;

namespace KohiLink.Api.Endpoints;

public sealed record ChangeTemporaryPasswordRequest(
    string Email,
    string TemporaryPassword,
    string NewPassword);

public static class TemporaryPasswordEndpoints
{
    public static IEndpointRouteBuilder MapTemporaryPasswordChange(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/auth/change-temporary-password", async (
            ChangeTemporaryPasswordRequest request,
            ChangeTemporaryPasswordHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new ChangeTemporaryPasswordCommand(
                    request.Email,
                    request.TemporaryPassword,
                    request.NewPassword),
                cancellationToken);

            if (result.IsInvalidCredentials)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Password change failed",
                    detail: "Email or temporary password is incorrect.");
            }

            if (!result.Succeeded)
            {
                return Results.ValidationProblem(result.Errors);
            }

            return Results.NoContent();
        })
        .WithName("ChangeTemporaryPassword")
        .WithTags("Accounts");

        return endpoints;
    }
}
