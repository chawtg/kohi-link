using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Infrastructure.Bookings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.Routing;

public sealed class RoutePlannerOptions
{
    public const string SectionName = "RoutePlanning";

    public int MaxDriversPerRun { get; set; } = 3;
    public int LongWaitMinutes { get; set; } = 60;
    public double DepotLatitude { get; set; } = -36.9;
    public double DepotLongitude { get; set; } = 174.82;
    public OpenRouteServicePlannerOptions OpenRouteService { get; set; } = new();
}

public sealed class OpenRouteServicePlannerOptions
{
    public string BaseAddress { get; set; } = "https://api.heigit.org/vroom/v0";
}

public sealed class OrsRoutePlanner(
    HttpClient httpClient,
    IOptions<RoutePlannerOptions> plannerOptions,
    IOptions<OpenRouteServiceOptions> serviceOptions,
    ILogger<OrsRoutePlanner> logger) : IRoutePlanner
{
    public async Task<RoutePlanResult> PlanAsync(
        RoutePlanInput input,
        CancellationToken cancellationToken)
    {
        if (!IsValidInput(input))
        {
            logger.LogWarning("A route planning request failed preflight validation.");
            throw new RoutePlanningUnavailableException(
                "Route suggestion is unavailable because the planning request could not be validated. "
                + "You can still assign pickups manually.");
        }

        var apiKey = serviceOptions.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogError("Route suggestion is unavailable because the planning API key is missing.");
            throw new RoutePlanningUnavailableException(
                "Route suggestion is unavailable because the planning service is not configured.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, string.Empty)
        {
            Content = JsonContent.Create(CreateRequest(input, plannerOptions.Value))
        };
        request.Headers.TryAddWithoutValidation("Authorization", apiKey);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(
                "Route planning service request failed ({ExceptionType}).",
                exception.GetType().Name);
            throw new RoutePlanningUnavailableException(
                "Route suggestion is unavailable. You can still assign pickups manually.",
                exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Route planning service request timed out.");
            throw new RoutePlanningUnavailableException(
                "Route suggestion timed out. You can still assign pickups manually.",
                exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                logger.LogWarning("Route planning service daily quota has been reached.");
                throw new RoutePlanningUnavailableException(
                    "Route suggestion is unavailable because the planning service daily quota has been reached. "
                    + "You can still assign pickups manually.");
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Route planning service rejected a request with HTTP status {StatusCode}.",
                    (int)response.StatusCode);
                throw new RoutePlanningUnavailableException(
                    "Route suggestion is unavailable because the planning service rejected the request. "
                    + "You can still assign pickups manually.");
            }

            try
            {
                using var document = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);
                return ReadResult(document.RootElement);
            }
            catch (JsonException exception)
            {
                logger.LogWarning("Route planning service returned an invalid response.");
                throw new RoutePlanningUnavailableException(
                    "Route suggestion is unavailable because the planning service returned an invalid response. "
                    + "You can still assign pickups manually.",
                    exception);
            }
            catch (InvalidOperationException exception)
            {
                logger.LogWarning("Route planning service returned an unexpected response shape.");
                throw new RoutePlanningUnavailableException(
                    "Route suggestion is unavailable because the planning service returned an invalid response. "
                    + "You can still assign pickups manually.",
                    exception);
            }
        }
    }

    private static object CreateRequest(RoutePlanInput input, RoutePlannerOptions options) =>
        new
        {
            jobs = input.Pickups.Select(pickup => new
            {
                id = pickup.Id,
                location = new[] { pickup.Longitude, pickup.Latitude },
                service = 0,
                amount = new[] { pickup.WeightGrams, pickup.VolumeCubicCentimetres },
                time_windows = new[]
                {
                    new[] { pickup.WindowStartSeconds, pickup.WindowEndSeconds }
                }
            }),
            vehicles = input.Vehicles.Select(vehicle => new
            {
                id = vehicle.Id,
                profile = "driving-car",
                start = new[] { options.DepotLongitude, options.DepotLatitude },
                capacity = new[]
                {
                    vehicle.CapacityWeightGrams,
                    vehicle.CapacityVolumeCubicCentimetres
                },
                time_window = new[] { vehicle.ShiftStartSeconds, vehicle.ShiftEndSeconds }
            })
        };

    private static bool IsValidInput(RoutePlanInput input) =>
        input.Pickups.Count > 0
        && input.Vehicles.Count is > 0 and <= 3
        && input.Pickups.Select(pickup => pickup.Id).Distinct().Count() == input.Pickups.Count
        && input.Vehicles.Select(vehicle => vehicle.Id).Distinct().Count() == input.Vehicles.Count
        && input.Pickups.All(pickup =>
            double.IsFinite(pickup.Latitude)
            && double.IsFinite(pickup.Longitude)
            && pickup.WeightGrams > 0
            && pickup.VolumeCubicCentimetres > 0
            && pickup.WindowStartSeconds >= 0
            && pickup.WindowStartSeconds < pickup.WindowEndSeconds
            && pickup.WindowEndSeconds <= 86_400)
        && input.Vehicles.All(vehicle =>
            vehicle.CapacityWeightGrams > 0
            && vehicle.CapacityVolumeCubicCentimetres > 0
            && vehicle.ShiftStartSeconds >= 0
            && vehicle.ShiftStartSeconds < vehicle.ShiftEndSeconds
            && vehicle.ShiftEndSeconds <= 86_400);

    private static RoutePlanResult ReadResult(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("routes", out var routesElement)
            || routesElement.ValueKind != JsonValueKind.Array
            || !root.TryGetProperty("unassigned", out var unassignedElement)
            || unassignedElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The response did not contain routes and unassigned arrays.");
        }

        var routes = new List<RoutePlanRoute>();
        foreach (var routeElement in routesElement.EnumerateArray())
        {
            var vehicleId = ReadInt(routeElement, "vehicle");
            var travelTimeSeconds = ReadInt(routeElement, "duration");
            var waitingTimeSeconds = ReadInt(routeElement, "waiting_time");
            if (!routeElement.TryGetProperty("steps", out var stepsElement)
                || stepsElement.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("The response route did not contain steps.");
            }

            int? departureSeconds = null;
            var stops = new List<RoutePlanStop>();
            foreach (var step in stepsElement.EnumerateArray())
            {
                var type = ReadString(step, "type");
                if (type == "start")
                {
                    departureSeconds = ReadInt(step, "arrival");
                }
                else if (type == "job")
                {
                    stops.Add(new RoutePlanStop(
                        ReadInt(step, "id"),
                        ReadInt(step, "arrival"),
                        ReadOptionalInt(step, "waiting_time")));
                }
            }

            if (!departureSeconds.HasValue)
            {
                throw new JsonException("The response route did not contain a depot departure.");
            }

            routes.Add(new RoutePlanRoute(
                vehicleId,
                departureSeconds.Value,
                travelTimeSeconds,
                waitingTimeSeconds,
                stops));
        }

        var unassigned = unassignedElement.EnumerateArray()
            .Select(job => ReadInt(job, "id"))
            .ToArray();
        return new(routes, unassigned);
    }

    private static int ReadInt(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var number))
        {
            throw new JsonException($"The response property {propertyName} was not an integer.");
        }

        return number;
    }

    private static int ReadOptionalInt(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out _)
            ? ReadInt(element, propertyName)
            : 0;

    private static string ReadString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"The response property {propertyName} was not a string.");
        }

        return value.GetString()!;
    }
}
