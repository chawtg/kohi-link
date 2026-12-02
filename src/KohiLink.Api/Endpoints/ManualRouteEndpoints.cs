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
public sealed record MoveSuggestedStopRequest(Guid? SourceRouteId, Guid TargetRouteId);
public sealed record FailDriverStopRequest(string? Reason, string? Note);
/// <summary>Requests a draft route suggestion for scheduled pickups on one date.</summary>
public sealed record SuggestRoutesRequest(DateOnly PickupDate, string[]? DriverIds);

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

        routes.MapGet("/suggestion", async (
            DateOnly? date,
            GetLatestRouteSuggestionHandler handler,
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
            return result is null ? Results.NotFound() : Results.Ok(result);
        })
        .WithName("GetLatestRouteSuggestion")
        .WithSummary("Get the latest route suggestion for a date")
        .WithDescription("Returns the latest completed draft suggestion, including unassigned pickups.")
        .Produces<CoordinatorRouteSuggestion>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        routes.MapPost("/suggest", async (
            SuggestRoutesRequest request,
            SuggestRoutesHandler handler,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new SuggestRoutesCommand(request.PickupDate, request.DriverIds),
                    cancellationToken);
                return result.Status switch
                {
                    SuggestRoutesStatus.Suggested => Results.Ok(result.Suggestion),
                    SuggestRoutesStatus.InvalidPickupDate => Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            ["pickupDate"] = ["A valid pickup date is required."]
                        }),
                    SuggestRoutesStatus.NoAvailableDrivers => Results.Conflict(new ProblemDetails
                    {
                        Status = StatusCodes.Status409Conflict,
                        Title = "No available drivers",
                        Detail = "No drivers with an available vehicle are working on this date."
                    }),
                    SuggestRoutesStatus.DriverSelectionRequired => Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            ["driverIds"] = ["Choose up to 3 drivers before suggesting routes."]
                        }),
                    SuggestRoutesStatus.InvalidDriverSelection => Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            ["driverIds"] = ["Choose up to 3 available drivers."]
                        }),
                    SuggestRoutesStatus.NoScheduledPickups => Results.Conflict(new ProblemDetails
                    {
                        Status = StatusCodes.Status409Conflict,
                        Title = "No scheduled pickups",
                        Detail = "There are no Scheduled pickups for this date."
                    }),
                    _ => throw new InvalidOperationException("Unknown route suggestion result.")
                };
            }
            catch (RoutePlanningUnavailableException exception)
            {
                return Results.Problem(
                    title: "Route suggestion is unavailable",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (InvalidRoutePlanException exception)
            {
                return Results.Problem(
                    title: "Route suggestion could not be verified",
                    detail: $"{exception.Message} You can still assign pickups manually.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
            catch (RoutePlanningConflictException exception)
            {
                return Results.Problem(
                    title: "Route planning data changed",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status409Conflict);
            }
        })
        .WithName("SuggestCoordinatorRoutes")
        .WithSummary("Suggest draft routes for scheduled pickups")
        .WithDescription(
            "Plans pickups for the selected date, saves valid results as drafts, "
            + "and leaves pickup statuses unchanged.")
        .Produces<CoordinatorRouteSuggestion>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status502BadGateway)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        routes.MapPost("/suggestion/{planningRunId:guid}/stops/{bookingId:guid}/move", async (
            Guid planningRunId,
            Guid bookingId,
            MoveSuggestedStopRequest request,
            MoveSuggestedStopHandler handler,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await handler.HandleAsync(
                    new MoveSuggestedStopCommand(
                        planningRunId,
                        bookingId,
                        request.SourceRouteId,
                        request.TargetRouteId),
                    cancellationToken);
                return result.Status switch
                {
                    MoveSuggestedStopStatus.Moved => Results.Ok(result.Suggestion),
                    MoveSuggestedStopStatus.NotFound => Results.NotFound(),
                    MoveSuggestedStopStatus.InvalidMove => Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            ["bookingId"] = ["The pickup must be unassigned or on a different draft route."]
                        }),
                    _ => throw new InvalidOperationException("Unknown suggested stop move result.")
                };
            }
            catch (RoutePlanningUnavailableException exception)
            {
                return Results.Problem(
                    title: "Route review is unavailable",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (InvalidRoutePlanException exception)
            {
                return Results.Problem(
                    title: "Route could not be recalculated",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status422UnprocessableEntity);
            }
            catch (RoutePlanningConflictException exception)
            {
                return Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Route suggestion changed",
                    Detail = exception.Message
                });
            }
        })
        .WithName("MoveSuggestedRouteStop")
        .WithSummary("Move a pickup between suggested routes and recalculate both routes")
        .Produces<CoordinatorRouteSuggestion>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        routes.MapPost("/{routeId:guid}/approve", async (
            Guid routeId,
            ClaimsPrincipal user,
            ApproveRouteHandler handler,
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
                    new ApproveRouteCommand(routeId, coordinatorId),
                    cancellationToken);
                return result.Status switch
                {
                    ApproveRouteStatus.Approved => Results.NoContent(),
                    ApproveRouteStatus.NotFound => Results.NotFound(),
                    ApproveRouteStatus.Conflict => Results.ValidationProblem(
                        result.Errors!.ToDictionary(pair => pair.Key, pair => pair.Value),
                        statusCode: StatusCodes.Status409Conflict),
                    ApproveRouteStatus.InvalidPickups => Results.ValidationProblem(
                        result.Errors!.ToDictionary(pair => pair.Key, pair => pair.Value)),
                    ApproveRouteStatus.OverCapacity => Results.ValidationProblem(
                        result.Errors!.ToDictionary(pair => pair.Key, pair => pair.Value),
                        statusCode: StatusCodes.Status409Conflict),
                    _ => throw new InvalidOperationException("Unknown route approval result.")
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
        })
        .WithName("ApproveSuggestedRoute")
        .WithSummary("Approve a draft route after validating vehicle capacity")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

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
