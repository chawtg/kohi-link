using System.Security.Claims;
using KohiLink.Application.Bookings;
using KohiLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KohiLink.Api.Endpoints;

public sealed record CreateBookingRequest(
    string? Address,
    string? AccessNotes,
    DateOnly PickupDate,
    string? Slot,
    string? ContactNumber,
    IReadOnlyList<BookingItemInput>? Items);

public sealed record CreateBookingResponse(string Reference, string Status);

public static class CustomerBookingEndpoints
{
    public static IEndpointRouteBuilder MapCustomerBookings(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/bookings", async (
            CreateBookingRequest request,
            ClaimsPrincipal user,
            CreateBookingHandler handler,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new CreateBookingCommand(
                        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
                        request.Address,
                        request.AccessNotes,
                        request.PickupDate,
                        request.Slot,
                        request.ContactNumber,
                        request.Items),
                    cancellationToken);

                if (!result.Succeeded)
                {
                    return Results.ValidationProblem(result.Errors);
                }

                return Results.Json(
                    new CreateBookingResponse(result.Reference!, "Requested"),
                    statusCode: StatusCodes.Status201Created);
            }
            catch (GeocodingUnavailableException exception)
            {
                return Results.Problem(
                    title: "Address lookup unavailable",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .RequireAuthorization(IdentityPolicies.CustomerOnly)
        .WithName("CreateCustomerBooking")
        .WithTags("Bookings");

        return endpoints;
    }
}
