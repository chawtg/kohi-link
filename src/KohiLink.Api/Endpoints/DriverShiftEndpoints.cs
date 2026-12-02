using KohiLink.Application.Fleet;
using KohiLink.Infrastructure.Identity;

namespace KohiLink.Api.Endpoints;

public sealed record SetDriverShiftRequest(
    string DriverId,
    DateOnly ShiftDate,
    string? StartTime,
    string? EndTime,
    Guid VehicleId);

public static class DriverShiftEndpoints
{
    public static IEndpointRouteBuilder MapDriverShifts(this IEndpointRouteBuilder endpoints)
    {
        var shifts = endpoints.MapGroup("/api/coordinator/shifts")
            .RequireAuthorization(IdentityPolicies.CoordinatorOnly)
            .WithTags("Coordinator fleet");

        shifts.MapPost("/", async (
            SetDriverShiftRequest request,
            SetDriverShiftHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new SetDriverShiftCommand(
                    request.DriverId,
                    request.ShiftDate,
                    request.StartTime,
                    request.EndTime,
                    request.VehicleId),
                cancellationToken);
            if (!result.Succeeded)
            {
                var statusCode = result.IsNotFound
                    ? StatusCodes.Status404NotFound
                    : result.IsConflict
                        ? StatusCodes.Status409Conflict
                        : StatusCodes.Status400BadRequest;
                return Results.ValidationProblem(result.Errors, statusCode: statusCode);
            }

            return Results.NoContent();
        })
        .WithName("SetDriverShift");

        shifts.MapGet("/", async (
            DateOnly? date,
            ListDriverShiftsHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["date"] = ["A shift date is required."]
                    });
            }

            var result = await handler.HandleAsync(date.Value, cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListDriverShifts");

        var drivers = endpoints.MapGroup("/api/coordinator/drivers")
            .RequireAuthorization(IdentityPolicies.CoordinatorOnly)
            .WithTags("Coordinator fleet");
        drivers.MapGet("/available", async (
            DateOnly? date,
            ListDriverShiftsHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!date.HasValue)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["date"] = ["A date is required."]
                    });
            }

            var result = await handler.HandleAsync(date.Value, cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListAvailableDriversForDate");

        return endpoints;
    }
}
