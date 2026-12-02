using System.Security.Claims;
using KohiLink.Application.Bookings;
using KohiLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KohiLink.Api.Endpoints;

public static class CoordinatorBookingEndpoints
{
    public static IEndpointRouteBuilder MapCoordinatorBookings(this IEndpointRouteBuilder endpoints)
    {
        var bookings = endpoints.MapGroup("/api/coordinator/bookings")
            .RequireAuthorization(IdentityPolicies.CoordinatorOnly)
            .WithTags("Coordinator bookings");

        bookings.MapGet("/", async (
            string? status,
            DateOnly? pickupDate,
            string? area,
            ListCoordinatorBookingsHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new ListCoordinatorBookingsQuery(status, pickupDate, area),
                cancellationToken);

            return result.Succeeded
                ? Results.Ok(result.Bookings)
                : Results.ValidationProblem(result.Errors);
        })
        .WithName("ListCoordinatorBookings");

        bookings.MapGet("/{bookingId:guid}", async (
            Guid bookingId,
            GetCoordinatorBookingHandler handler,
            CancellationToken cancellationToken) =>
        {
            var booking = await handler.HandleAsync(bookingId, cancellationToken);
            return booking is null ? Results.NotFound() : Results.Ok(booking);
        })
        .WithName("GetCoordinatorBooking");

        bookings.MapGet("/{bookingId:guid}/history", async (
            Guid bookingId,
            GetCoordinatorBookingStatusHistoryHandler handler,
            CancellationToken cancellationToken) =>
        {
            var history = await handler.HandleAsync(bookingId, cancellationToken);
            return history is null ? Results.NotFound() : Results.Ok(history);
        })
        .WithName("GetCoordinatorBookingStatusHistory");

        bookings.MapPost("/{bookingId:guid}/accept", async (
            Guid bookingId,
            ClaimsPrincipal user,
            AcceptCoordinatorBookingHandler handler,
            CancellationToken cancellationToken) =>
        {
            var coordinatorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(coordinatorId))
            {
                return Results.Unauthorized();
            }

            AcceptCoordinatorBookingStatus result;
            try
            {
                result = await handler.HandleAsync(
                    new AcceptCoordinatorBookingCommand(bookingId, coordinatorId),
                    cancellationToken);
            }
            catch (BookingConcurrencyException exception)
            {
                return Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Pickup was changed",
                    Detail = exception.Message
                });
            }

            return result switch
            {
                AcceptCoordinatorBookingStatus.Accepted => Results.Ok(new { status = "Scheduled" }),
                AcceptCoordinatorBookingStatus.NotFound => Results.NotFound(),
                AcceptCoordinatorBookingStatus.InvalidStatus => Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Pickup cannot be accepted",
                    Detail = "Only Requested or Rescheduled pickups can be accepted."
                }),
                _ => throw new InvalidOperationException("Unknown booking acceptance result.")
            };
        })
        .WithName("AcceptCoordinatorBooking");

        return endpoints;
    }
}
