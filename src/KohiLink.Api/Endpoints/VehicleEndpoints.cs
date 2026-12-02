using KohiLink.Application.Fleet;
using KohiLink.Infrastructure.Identity;

namespace KohiLink.Api.Endpoints;

public sealed record CreateVehicleRequest(
    string Registration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3);

public sealed record UpdateVehicleRequest(
    string Registration,
    decimal MaxLoadKg,
    decimal CargoVolumeM3,
    bool IsAvailable);

public static class VehicleEndpoints
{
    public static IEndpointRouteBuilder MapVehicles(this IEndpointRouteBuilder endpoints)
    {
        var vehicles = endpoints.MapGroup("/api/coordinator/vehicles")
            .RequireAuthorization(IdentityPolicies.CoordinatorOnly)
            .WithTags("Coordinator fleet");

        vehicles.MapGet("/", async (
            ListVehiclesHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                availableOnly: false,
                date: null,
                exceptDriverId: null,
                cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListVehicles");

        vehicles.MapGet("/available", async (
            DateOnly? date,
            string? driverId,
            ListVehiclesHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                availableOnly: true,
                date,
                driverId,
                cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListAvailableVehicles");

        vehicles.MapPost("/", async (
            CreateVehicleRequest request,
            CreateVehicleHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new CreateVehicleCommand(
                    request.Registration,
                    request.MaxLoadKg,
                    request.CargoVolumeM3),
                cancellationToken);
            if (!result.Succeeded)
            {
                var statusCode = result.IsConflict
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest;
                return Results.ValidationProblem(result.Errors, statusCode: statusCode);
            }

            return Results.Created("/api/coordinator/vehicles", null);
        })
        .WithName("CreateVehicle");

        vehicles.MapPut("/{id:guid}", async (
            Guid id,
            UpdateVehicleRequest request,
            UpdateVehicleHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(
                new UpdateVehicleCommand(
                    id,
                    request.Registration,
                    request.MaxLoadKg,
                    request.CargoVolumeM3,
                    request.IsAvailable),
                cancellationToken);
            if (!result.Succeeded)
            {
                if (result.IsNotFound)
                {
                    return Results.NotFound();
                }

                var statusCode = result.IsConflict
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest;
                return Results.ValidationProblem(result.Errors, statusCode: statusCode);
            }

            return Results.NoContent();
        })
        .WithName("UpdateVehicle");

        return endpoints;
    }
}
