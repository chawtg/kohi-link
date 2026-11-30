using System.Security.Claims;
using KohiLink.Application.Bookings;
using KohiLink.Domain.Bookings;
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
public sealed record CustomerBookingResponse(
    string Reference,
    DateOnly PickupDate,
    string Slot,
    string Status);

public static class CustomerBookingEndpoints
{
    public static IEndpointRouteBuilder MapCustomerBookings(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/bookings", async (
            ClaimsPrincipal user,
            ListCustomerBookingsHandler handler,
            CancellationToken cancellationToken) =>
        {
            var bookings = await handler.HandleAsync(
                user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
                cancellationToken);

            return Results.Ok(bookings.Select(booking => new CustomerBookingResponse(
                booking.Reference,
                booking.PickupDate,
                booking.Slot,
                booking.Status == BookingStatus.EnRoute ? "En route" : booking.Status.ToString())));
        })
        .RequireAuthorization(IdentityPolicies.CustomerOnly)
        .WithName("ListCustomerBookings")
        .WithTags("Bookings");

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
