using System.Security.Claims;
using KohiLink.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KohiLink.Api.Endpoints;

public sealed record SignInRequest(string Email, string Password);
public sealed record SignInResponse(string Role, bool MustChangePassword = false);

public static class SignInEndpoints
{
    public static IEndpointRouteBuilder MapSignIn(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/auth/login", async (
            SignInRequest request,
            SignInHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new SignInCommand(request.Email, request.Password),
                cancellationToken);

            if (!result.Succeeded)
            {
                return Results.Json(
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status401Unauthorized,
                        Title = "Sign-in failed",
                        Detail = "Email or password is incorrect"
                    },
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            return Results.Ok(new SignInResponse(result.Role!, result.MustChangePassword));
        })
        .WithName("SignIn")
        .WithTags("Accounts");

        endpoints.MapPost("/api/auth/logout", async (
            SignInManager<KohiLink.Infrastructure.Identity.KohiLinkIdentityUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.Ok();
        })
        .RequireAuthorization()
        .WithName("SignOut")
        .WithTags("Accounts");

        endpoints.MapGet("/api/auth/me", (
            ClaimsPrincipal user) =>
        {
            var role = user.FindFirstValue(ClaimTypes.Role);
            return role is null
                ? Results.Unauthorized()
                : Results.Ok(new SignInResponse(role));
        })
        .RequireAuthorization()
        .WithName("GetCurrentSession")
        .WithTags("Accounts");

        return endpoints;
    }
}
