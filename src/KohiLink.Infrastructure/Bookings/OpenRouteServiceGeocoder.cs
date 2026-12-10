using System.Text.Json;
using KohiLink.Application.Bookings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.Bookings;

public sealed class OpenRouteServiceOptions
{
    public const string SectionName = "Geocoding:OpenRouteService";

    public string BaseAddress { get; set; } = "https://api.heigit.org/pelias/v1/";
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

        using var document = await SendAndParseAsync("search", address, cancellationToken);
        if (!TryGetFeatures(document.RootElement, out var features))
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

            if (IsInServiceArea(feature, serviceArea))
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

    public async Task<IReadOnlyList<AddressSuggestion>> SuggestAsync(
        string query,
        string serviceArea,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            logger.LogError("OpenRouteService geocoding is not configured because its API key is missing.");
            throw new GeocodingUnavailableException("Address lookup is not configured.");
        }

        using var document = await SendAndParseAsync("autocomplete", query, cancellationToken);
        if (!TryGetFeatures(document.RootElement, out var features))
        {
            logger.LogWarning("OpenRouteService autocomplete returned an unexpected response shape.");
            throw new GeocodingUnavailableException("Address lookup is temporarily unavailable.");
        }

        var suggestions = new List<AddressSuggestion>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var feature in features.EnumerateArray())
        {
            if (!TryReadLocation(feature, out var location)
                || !IsNewZealand(location.Country)
                || !IsInServiceArea(feature, serviceArea))
            {
                continue;
            }

            var properties = feature.GetProperty("properties");
            var label = FirstNonEmpty(
                GetString(properties, "label"),
                GetSuggestionLabel(properties, location));
            if (!string.IsNullOrWhiteSpace(label) && label.Length <= 500 && labels.Add(label))
            {
                suggestions.Add(new AddressSuggestion(label));
            }
        }

        return suggestions;
    }

    private async Task<JsonDocument> SendAndParseAsync(
        string operation,
        string text,
        CancellationToken cancellationToken)
    {
        using var response = await SendWithRetriesAsync(operation, text, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "OpenRouteService {Operation} returned HTTP status {StatusCode}.",
                operation,
                (int)response.StatusCode);
            throw new GeocodingUnavailableException("Address lookup is temporarily unavailable.");
        }

        try
        {
            return await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            logger.LogWarning("OpenRouteService {Operation} returned an invalid response.", operation);
            throw new GeocodingUnavailableException(
                "Address lookup is temporarily unavailable.",
                exception);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(
                "OpenRouteService {Operation} response could not be read ({ExceptionType}).",
                operation,
                exception.GetType().Name);
            throw new GeocodingUnavailableException(
                "Address lookup is temporarily unavailable.",
                exception);
        }
        catch (IOException exception)
        {
            logger.LogWarning(
                "OpenRouteService {Operation} response could not be read ({ExceptionType}).",
                operation,
                exception.GetType().Name);
            throw new GeocodingUnavailableException(
                "Address lookup is temporarily unavailable.",
                exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "OpenRouteService {Operation} response timed out ({ExceptionType}).",
                operation,
                exception.GetType().Name);
            throw new GeocodingUnavailableException(
                "Address lookup is temporarily unavailable.",
                exception);
        }
    }

    private async Task<HttpResponseMessage> SendWithRetriesAsync(
        string operation,
        string text,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{operation}?text={Uri.EscapeDataString(text)}&size=10&boundary.country=NZL&api_key={Uri.EscapeDataString(options.Value.ApiKey)}");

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
            GetString(properties, "county")) ?? string.Empty;
        var suburb = FirstNonEmpty(
            GetString(properties, "locality"),
            GetString(properties, "neighbourhood"),
            GetString(properties, "county"),
            region) ?? region;
        location = new GeocodedAddress(suburb, region, countryCode ?? country ?? string.Empty, latitude, longitude);
        return true;
    }

    private static bool TryGetFeatures(JsonElement root, out JsonElement features)
    {
        features = default;
        return root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("features", out features)
            && features.ValueKind == JsonValueKind.Array;
    }

    private static string? GetSuggestionLabel(JsonElement properties, GeocodedAddress location)
    {
        var name = GetString(properties, "name");
        var houseNumber = GetString(properties, "housenumber");
        var street = GetString(properties, "street");
        var addressLine = string.Join(' ', new[] { houseNumber, street }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        var firstPart = FirstNonEmpty(name, addressLine);
        return string.Join(", ", new[]
            {
                firstPart,
                location.Suburb,
                location.Region,
                "New Zealand"
            }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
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

    private static bool IsInServiceArea(JsonElement feature, string serviceArea)
    {
        var properties = feature.GetProperty("properties");
        var country = FirstNonEmpty(
            GetString(properties, "country_a"),
            GetString(properties, "country"));
        var regionCode = FirstNonEmpty(
            GetString(properties, "region_a"),
            GetString(properties, "region"));
        return IsServiceAreaName(GetString(properties, "region"), serviceArea)
            || IsServiceAreaName(GetString(properties, "county"), serviceArea)
            || IsServiceAreaCode(regionCode, country, serviceArea);
    }

    private static bool IsServiceAreaName(string? name, string serviceArea) =>
        string.Equals(name, serviceArea, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, $"{serviceArea} Region", StringComparison.OrdinalIgnoreCase);

    private static bool IsServiceAreaCode(string? regionCode, string? countryCode, string serviceArea) =>
        string.Equals(serviceArea, "Auckland", StringComparison.OrdinalIgnoreCase)
        && IsNewZealand(countryCode)
        && (string.Equals(regionCode, "AU", StringComparison.OrdinalIgnoreCase)
            || string.Equals(regionCode, "AUK", StringComparison.OrdinalIgnoreCase));
}
