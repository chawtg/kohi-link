using System.Security.Claims;
using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Infrastructure.Identity;
using KohiLink.Infrastructure.Routing;
using Microsoft.AspNetCore.Mvc;

namespace KohiLink.Api.Endpoints;

public sealed record AssignManualRouteRequest(
    string DriverId,
    DateOnly PickupDate,
    Guid[]? BookingIds);

public sealed record ReorderManualRouteRequest(Guid[]? BookingIds);
public sealed record FailDriverStopRequest(string? Reason, string? Note);

public static class ManualRouteEndpoints
{
    public static IEndpointRouteBuilder MapManualRoutes(this IEndpointRouteBuilder endpoints)
    {
        var routes = endpoints.MapGroup("/api/coordinator/routes")
            .RequireAuthorization(IdentityPolicies.CoordinatorOnly)
            .WithTags("Coordinator routes");

        routes.MapGet("/pickups", async (
            DateOnly? date,
            ListManualPickupsHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["date"] = ["A pickup date is required."]
                });
            }

            var result = await handler.HandleAsync(
                new ListManualPickupsQuery(date.Value),
                cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListScheduledPickupsForManualAssignment");

        routes.MapGet("/drivers", async (
            DateOnly? date,
            ListManualRouteDriversHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["date"] = ["A pickup date is required."]
                });
            }

            var result = await handler.HandleAsync(date.Value, cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListManualRouteDrivers");

        routes.MapGet("/", async (
            DateOnly? date,
            ListCoordinatorRoutesHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["date"] = ["A pickup date is required."]
                });
            }

            var result = await handler.HandleAsync(date.Value, cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListCoordinatorRoutes");

        routes.MapPost("/", async (
            AssignManualRouteRequest request,
            ClaimsPrincipal user,
            AssignManualRouteHandler handler,
            CancellationToken cancellationToken) =>
        {
            var coordinatorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(coordinatorId))
            {
                return Results.Unauthorized();
            }

            try
            {
                var result = await handler.HandleAsync(
                    new AssignManualRouteCommand(
                        request.DriverId,
                        request.PickupDate,
                        request.BookingIds,
                        coordinatorId),
                    cancellationToken);
                return result.Status switch
                {
                    AssignManualRouteStatus.Assigned =>
                        Results.Ok(new { routeId = result.RouteId, status = "Approved" }),
                    AssignManualRouteStatus.Conflict => Results.ValidationProblem(
                        result.Errors!.ToDictionary(pair => pair.Key, pair => pair.Value),
                        statusCode: StatusCodes.Status409Conflict),
                    AssignManualRouteStatus.InvalidPickups =>
                        Results.ValidationProblem(
                            result.Errors!.ToDictionary(pair => pair.Key, pair => pair.Value)),
                    AssignManualRouteStatus.OverCapacity => Results.ValidationProblem(
                        result.Errors!.ToDictionary(pair => pair.Key, pair => pair.Value),
                        statusCode: StatusCodes.Status409Conflict),
                    _ => throw new InvalidOperationException(
                        "Unknown manual route assignment result.")
                };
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
            catch (ManualRouteConcurrencyException exception)
            {
                return Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Route was changed",
                    Detail = exception.Message
                });
            }
        })
        .WithName("AssignManualRoute");

        routes.MapPut("/{routeId:guid}/stops", async (
            Guid routeId,
            ReorderManualRouteRequest request,
            ReorderManualRouteHandler handler,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new ReorderManualRouteCommand(routeId, request.BookingIds),
                    cancellationToken);
                return result switch
                {
                    ReorderManualRouteStatus.Saved => Results.NoContent(),
                    ReorderManualRouteStatus.NotFound => Results.NotFound(),
                    ReorderManualRouteStatus.InvalidOrder => Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            ["bookingIds"] = [
                                "The order must contain every route stop exactly once."
                            ]
                        }),
                    _ => throw new InvalidOperationException("Unknown route reorder result.")
                };
            }
            catch (ManualRouteConcurrencyException exception)
            {
                return Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Route was changed",
                    Detail = exception.Message
                });
            }
        })
        .WithName("ReorderManualRouteStops");

        endpoints.MapGet("/api/driver/route", async (
            DateOnly? date,
            ClaimsPrincipal user,
            GetDriverRouteHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["date"] = ["A route date is required."]
                });
            }

            var driverId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(driverId))
            {
                return Results.Unauthorized();
            }

            var route = await handler.HandleAsync(driverId, date.Value, cancellationToken);
            return route is null ? Results.NotFound() : Results.Ok(route);
        })
        .RequireAuthorization(IdentityPolicies.DriverOnly)
        .WithTags("Driver route")
        .WithName("GetDriverRoute");

        var driverStops = endpoints.MapGroup("/api/driver/route/stops/{bookingId:guid}")
            .RequireAuthorization(IdentityPolicies.DriverOnly)
            .WithTags("Driver route");
        MapDriverStopAction(driverStops, "/start", DriverStopAction.Start, "StartDriverStop");
        MapDriverStopAction(driverStops, "/arrive", DriverStopAction.Arrive, "ArriveAtDriverStop");
        MapDriverStopAction(driverStops, "/collect", DriverStopAction.Collect, "CollectDriverStop");
        MapDriverStopFailure(driverStops);

        return endpoints;
    }

    private static void MapDriverStopAction(
        RouteGroupBuilder endpoints,
        string pattern,
        DriverStopAction action,
        string name)
    {
        endpoints.MapPost(pattern, async (
            Guid bookingId,
            DateOnly? date,
            ClaimsPrincipal user,
            UpdateDriverStopHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["date"] = ["A route date is required."]
                });
            }

            var driverId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(driverId))
            {
                return Results.Unauthorized();
            }

            try
            {
                var result = await handler.HandleAsync(
                    new UpdateDriverStopCommand(driverId, date.Value, bookingId, action),
                    cancellationToken);
                return result switch
                {
                    UpdateDriverStopStatus.Succeeded => Results.NoContent(),
                    UpdateDriverStopStatus.NotFound => Results.NotFound(),
                    UpdateDriverStopStatus.InvalidTransition => Results.Conflict(
                        new ProblemDetails
                        {
                            Status = StatusCodes.Status409Conflict,
                            Title = "Invalid stop transition",
                            Detail = "The stop cannot be changed from its current status."
                        }),
                    _ => throw new InvalidOperationException("Unknown driver stop update result.")
                };
            }
            catch (ManualRouteConcurrencyException exception)
            {
                return Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Stop was changed",
                    Detail = exception.Message
                });
            }
        })
        .WithName(name);
    }

    private static void MapDriverStopFailure(RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/failed", async (
            Guid bookingId,
            DateOnly? date,
            FailDriverStopRequest request,
            ClaimsPrincipal user,
            UpdateDriverStopHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["date"] = ["A route date is required."]
                });
            }

            var driverId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(driverId))
            {
                return Results.Unauthorized();
            }

            try
            {
                var result = await handler.HandleAsync(
                    new UpdateDriverStopCommand(
                        driverId,
                        date.Value,
                        bookingId,
                        DriverStopAction.Fail,
                        request.Reason,
                        request.Note),
                    cancellationToken);
                return result switch
                {
                    UpdateDriverStopStatus.Succeeded => Results.NoContent(),
                    UpdateDriverStopStatus.NotFound => Results.NotFound(),
                    UpdateDriverStopStatus.InvalidTransition => Results.Conflict(
                        new ProblemDetails
                        {
                            Status = StatusCodes.Status409Conflict,
                            Title = "Invalid stop transition",
                            Detail = "The stop cannot be changed from its current status."
                        }),
                    UpdateDriverStopStatus.MissingFailureReason => Results.ValidationProblem(
                        new Dictionary<string, string[]> { ["reason"] = ["Select a reason"] }),
                    UpdateDriverStopStatus.InvalidFailureReason => Results.ValidationProblem(
                        new Dictionary<string, string[]> { ["reason"] = ["Select a valid reason"] }),
                    UpdateDriverStopStatus.InvalidFailureNote => Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            ["note"] = ["Enter a note between 1 and 200 characters"]
                        }),
                    _ => throw new InvalidOperationException("Unknown driver stop update result.")
                };
            }
            catch (ManualRouteConcurrencyException exception)
            {
                return Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Stop was changed",
                    Detail = exception.Message
                });
            }
        })
        .WithName("FailDriverStop");
    }

}
