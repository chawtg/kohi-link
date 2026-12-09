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

public sealed record BookingSizePresetResponse(
    string Name,
    int MaxLengthCm,
    int MaxWidthCm,
    int MaxHeightCm);
public sealed record BookingConfigurationResponse(
    decimal MinItemWeightKg,
    decimal MaxItemWeightKg,
    IReadOnlyList<BookingSizePresetResponse> SizePresets);
public sealed record CreateBookingResponse(string Reference, string Status);
public sealed record AddressSuggestionsRequest(string? Query);
public sealed record AddressSuggestionsResponse(IReadOnlyList<string> Suggestions);
public sealed record AddressValidationRequest(string? Address);
public sealed record AddressValidationResponse(string Status);
public sealed record CustomerBookingResponse(
    string Reference,
    DateOnly PickupDate,
    string Slot,
    string Status,
    bool CanCancel,
    string? CancellationUnavailableMessage,
    bool CanReschedule,
    string? ReschedulingUnavailableMessage);
public sealed record RescheduleCustomerBookingRequest(DateOnly PickupDate, string? Slot);

public static class CustomerBookingEndpoints
{
    public static IEndpointRouteBuilder MapCustomerBookings(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/bookings/address-suggestions", async (
            AddressSuggestionsRequest request,
            BookingRules rules,
            IAddressGeocoder geocoder,
            CancellationToken cancellationToken) =>
        {
            if (request.Query?.Length > 500)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["query"] = ["Search text must be no more than 500 characters."]
                });
            }

            var query = request.Query?.Trim() ?? string.Empty;
            if (query.Length < 3)
            {
                return Results.Ok(new AddressSuggestionsResponse([]));
            }

            try
            {
                var suggestions = await geocoder.SuggestAsync(
                    query,
                    rules.ServiceArea.City,
                    cancellationToken);
                return Results.Ok(new AddressSuggestionsResponse(
                    suggestions.Select(suggestion => suggestion.Label).ToArray()));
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
        .WithName("GetPickupAddressSuggestions")
        .WithTags("Bookings");

        endpoints.MapPost("/api/bookings/address-validation", async (
            AddressValidationRequest request,
            BookingRules rules,
            IAddressGeocoder geocoder,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Address))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["address"] = ["Enter a pickup address."]
                });
            }

            if (request.Address.Trim().Length > 500)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["address"] = ["Pickup address must be no more than 500 characters."]
                });
            }

            try
            {
                var lookup = await geocoder.LocateAsync(
                    request.Address.Trim(),
                    rules.ServiceArea.City,
                    cancellationToken);
                return Results.Ok(new AddressValidationResponse(lookup.Status switch
                {
                    AddressLookupStatus.Found => "found",
                    AddressLookupStatus.NotFound => "notFound",
                    AddressLookupStatus.OutsideServiceArea => "outsideServiceArea",
                    _ => throw new InvalidOperationException("Unknown address lookup status.")
                }));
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
        .WithName("ValidatePickupAddress")
        .WithTags("Bookings");

        endpoints.MapGet("/api/bookings/config", (BookingRules rules) =>
            Results.Ok(new BookingConfigurationResponse(
                rules.MinItemWeightKg,
                rules.MaxItemWeightKg,
                rules.SizePresets.Select(preset => new BookingSizePresetResponse(
                    preset.Name,
                    preset.MaxLengthCm,
                    preset.MaxWidthCm,
                    preset.MaxHeightCm)).ToArray())))
        .RequireAuthorization(IdentityPolicies.CustomerOnly)
        .WithName("GetCustomerBookingConfiguration")
        .WithTags("Bookings");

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
                booking.Status == BookingStatus.EnRoute ? "En route" : booking.Status.ToString(),
                booking.CanCancel,
                booking.CancellationUnavailableMessage,
                booking.CanReschedule,
                booking.ReschedulingUnavailableMessage)));
        })
        .RequireAuthorization(IdentityPolicies.CustomerOnly)
        .WithName("ListCustomerBookings")
        .WithTags("Bookings");

        endpoints.MapPost("/api/bookings/{reference}/cancel", async (
            string reference,
            ClaimsPrincipal user,
            CancelCustomerBookingHandler handler,
            CancellationToken cancellationToken) =>
        {
            var customerId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(customerId))
            {
                return Results.Unauthorized();
            }

            CancelCustomerBookingResult result;
            try
            {
                result = await handler.HandleAsync(
                    new CancelCustomerBookingCommand(customerId, reference),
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

            return result.Status switch
            {
                CancelCustomerBookingStatus.Cancelled => Results.Ok(new { status = "Cancelled" }),
                CancelCustomerBookingStatus.NotFound => Results.NotFound(),
                CancelCustomerBookingStatus.NotAvailable => Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Pickup cannot be cancelled",
                    Detail = result.Message
                }),
                _ => throw new InvalidOperationException("Unknown booking cancellation result.")
            };
        })
        .RequireAuthorization(IdentityPolicies.CustomerOnly)
        .WithName("CancelCustomerBooking")
        .WithTags("Bookings");

        endpoints.MapPost("/api/bookings/{reference}/reschedule", async (
            string reference,
            RescheduleCustomerBookingRequest request,
            ClaimsPrincipal user,
            RescheduleCustomerBookingHandler handler,
            CancellationToken cancellationToken) =>
        {
            var customerId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(customerId))
            {
                return Results.Unauthorized();
            }

            RescheduleCustomerBookingResult result;
            try
            {
                result = await handler.HandleAsync(
                    new RescheduleCustomerBookingCommand(
                        customerId,
                        reference,
                        request.PickupDate,
                        request.Slot),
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

            return result.Status switch
            {
                RescheduleCustomerBookingStatus.Rescheduled =>
                    Results.Ok(new { status = "Rescheduled" }),
                RescheduleCustomerBookingStatus.NotFound => Results.NotFound(),
                RescheduleCustomerBookingStatus.NotAvailable => Results.Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Pickup cannot be rescheduled",
                    Detail = result.Message
                }),
                RescheduleCustomerBookingStatus.InvalidRequest =>
                    Results.ValidationProblem(result.Errors),
                _ => throw new InvalidOperationException("Unknown booking rescheduling result.")
            };
        })
        .RequireAuthorization(IdentityPolicies.CustomerOnly)
        .WithName("RescheduleCustomerBooking")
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
