using System.Text.Json;
using KohiLink.Application.Bookings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.Bookings;

public sealed class OpenRouteServiceOptions
{
    public const string SectionName = "Geocoding:OpenRouteService";

    public string BaseAddress { get; set; } = "https://api.openrouteservice.org/";
    public string ApiKey { get; set; } = string.Empty;
}

public sealed class OpenRouteServiceGeocoder(
    HttpClient httpClient,
    IOptions<OpenRouteServiceOptions> options,
    ILogger<OpenRouteServiceGeocoder> logger) : IAddressGeocoder
{
    private const int MaximumAttempts = 3;

    public async Task<AddressLookupResult> LocateAsync(
        string address,
        string serviceArea,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            logger.LogError("OpenRouteService geocoding is not configured because its API key is missing.");
            throw new GeocodingUnavailableException("Address lookup is not configured.");
        }

        using var response = await SendWithRetriesAsync(address, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "OpenRouteService address lookup returned HTTP status {StatusCode}.",
                (int)response.StatusCode);
            throw new GeocodingUnavailableException("Address lookup is temporarily unavailable.");
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            logger.LogWarning("OpenRouteService address lookup returned an invalid response.");
            throw new GeocodingUnavailableException("Address lookup is temporarily unavailable.", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("features", out var features)
                || features.ValueKind != JsonValueKind.Array)
            {
                logger.LogWarning("OpenRouteService address lookup returned an unexpected response shape.");
                throw new GeocodingUnavailableException("Address lookup is temporarily unavailable.");
            }

            if (features.GetArrayLength() == 0)
            {
                return new AddressLookupResult(AddressLookupStatus.NotFound);
            }

            GeocodedAddress? firstLocatedAddress = null;
            var invalidFeatureCount = 0;
            foreach (var feature in features.EnumerateArray())
            {
                if (!TryReadLocation(feature, out var location))
                {
                    invalidFeatureCount++;
                    continue;
                }

                firstLocatedAddress ??= location;
                if (!IsNewZealand(location.Country))
                {
                    continue;
                }

                if (IsInServiceArea(location.Region, serviceArea))
                {
                    return new AddressLookupResult(AddressLookupStatus.Found, location);
                }
            }

            if (firstLocatedAddress is null && invalidFeatureCount > 0)
            {
                logger.LogWarning("OpenRouteService address lookup returned no usable locations.");
                throw new GeocodingUnavailableException("Address lookup is temporarily unavailable.");
            }

            return firstLocatedAddress is null
                ? new AddressLookupResult(AddressLookupStatus.NotFound)
                : new AddressLookupResult(AddressLookupStatus.OutsideServiceArea);
        }
    }

    private async Task<HttpResponseMessage> SendWithRetriesAsync(
        string address,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"geocode/search?text={Uri.EscapeDataString(address)}&size=10");
            request.Headers.TryAddWithoutValidation("Authorization", options.Value.ApiKey);

            HttpResponseMessage response;
            try
            {
                response = await httpClient.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                if (attempt == MaximumAttempts)
                {
                    logger.LogWarning(
                        "OpenRouteService address lookup failed after {Attempts} attempts ({ExceptionType}).",
                        attempt,
                        exception.GetType().Name);
                    throw new GeocodingUnavailableException(
                        "Address lookup is temporarily unavailable.",
                        exception);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                continue;
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt == MaximumAttempts)
                {
                    logger.LogWarning(
                        "OpenRouteService address lookup timed out after {Attempts} attempts ({ExceptionType}).",
                        attempt,
                        exception.GetType().Name);
                    throw new GeocodingUnavailableException(
                        "Address lookup is temporarily unavailable.",
                        exception);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                continue;
            }

            if ((int)response.StatusCode >= 500 && attempt < MaximumAttempts)
            {
                response.Dispose();
                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                continue;
            }

            return response;
        }

        throw new InvalidOperationException("The OpenRouteService retry loop ended unexpectedly.");
    }

    private static bool TryReadLocation(JsonElement feature, out GeocodedAddress location)
    {
        location = default!;
        if (feature.ValueKind != JsonValueKind.Object
            || !feature.TryGetProperty("properties", out var properties)
            || properties.ValueKind != JsonValueKind.Object
            || !feature.TryGetProperty("geometry", out var geometry)
            || geometry.ValueKind != JsonValueKind.Object
            || !geometry.TryGetProperty("coordinates", out var coordinates)
            || coordinates.ValueKind != JsonValueKind.Array
            || coordinates.GetArrayLength() < 2)
        {
            return false;
        }

        if (coordinates[0].ValueKind != JsonValueKind.Number
            || coordinates[1].ValueKind != JsonValueKind.Number
            || !coordinates[0].TryGetDouble(out var longitude)
            || !coordinates[1].TryGetDouble(out var latitude))
        {
            return false;
        }

        if (!double.IsFinite(latitude) || !double.IsFinite(longitude))
        {
            return false;
        }

        var country = GetString(properties, "country");
        var countryCode = GetString(properties, "country_a");
        var region = FirstNonEmpty(
            GetString(properties, "region"),
            GetString(properties, "county"),
            GetString(properties, "locality")) ?? string.Empty;
        var suburb = FirstNonEmpty(
            GetString(properties, "locality"),
            GetString(properties, "neighbourhood"),
            GetString(properties, "county"),
            region) ?? region;
        location = new GeocodedAddress(suburb, region, countryCode ?? country ?? string.Empty, latitude, longitude);
        return true;
    }

    private static string? GetString(JsonElement value, string propertyName) =>
        value.TryGetProperty(propertyName, out var property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static bool IsNewZealand(string? country) =>
        string.Equals(country, "NZ", StringComparison.OrdinalIgnoreCase)
        || string.Equals(country, "NZL", StringComparison.OrdinalIgnoreCase)
        || string.Equals(country, "New Zealand", StringComparison.OrdinalIgnoreCase);

    private static bool IsInServiceArea(string region, string serviceArea) =>
        string.Equals(region, serviceArea, StringComparison.OrdinalIgnoreCase)
        || string.Equals(region, $"{serviceArea} Region", StringComparison.OrdinalIgnoreCase);
}
