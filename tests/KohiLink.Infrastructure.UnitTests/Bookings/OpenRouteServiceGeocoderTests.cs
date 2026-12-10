using System.Net;
using System.Text.Json;
using KohiLink.Application.Bookings;
using KohiLink.Infrastructure.Bookings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.UnitTests.Bookings;

public sealed class OpenRouteServiceGeocoderTests
{
    [Fact]
    public async Task LocateAsync_ChoosesAucklandMatchAndUsesConfiguredAuthentication()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """
            {
              "features": [
                {
                  "properties": { "country_a": "NZ", "region": "Wellington", "locality": "Wellington" },
                  "geometry": { "coordinates": [174.7772, -41.2889] }
                },
                {
                  "properties": { "country_a": "NZ", "region": "Auckland", "locality": "Auckland Central" },
                  "geometry": { "coordinates": [174.7633, -36.8485] }
                }
              ]
            }
            """);
        var geocoder = CreateGeocoder(handler);

        var result = await geocoder.LocateAsync(
            "12 Queen Street, Auckland",
            "Auckland",
            CancellationToken.None);

        Assert.Equal(AddressLookupStatus.Found, result.Status);
        Assert.Equal("Auckland Central", result.Address?.Suburb);
        Assert.Equal(-36.8485, result.Address?.Latitude);
        Assert.Contains("text=12%20Queen%20Street%2C%20Auckland", handler.RequestUri);
        Assert.Contains("boundary.country=NZL", handler.RequestUri);
        Assert.Contains("size=10", handler.RequestUri);
        Assert.Contains("api_key=test-api-key", handler.RequestUri);
        Assert.Empty(handler.AuthorizationValues);
    }

    [Fact]
    public async Task LocateAsync_NewZealandAddressOutsideAuckland_ReturnsOutsideServiceArea()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """
            {
              "features": [
                {
                  "properties": { "country": "New Zealand", "region": "Wellington", "locality": "Wellington" },
                  "geometry": { "coordinates": [174.7772, -41.2889] }
                }
              ]
            }
            """);

        var result = await CreateGeocoder(handler).LocateAsync(
            "1 Lambton Quay, Wellington",
            "Auckland",
            CancellationToken.None);

        Assert.Equal(AddressLookupStatus.OutsideServiceArea, result.Status);
    }

    [Theory]
    [InlineData(
        "New Lynn",
        "AU",
        null,
        null,
        "New World New Lynn, New Lynn, AU, New Zealand",
        AddressLookupStatus.Found)]
    [InlineData("Albany", "Auckland", null, null, "Albany, Auckland, New Zealand", AddressLookupStatus.Found)]
    [InlineData("Pukekohe", "Auckland Region", null, null, "Pukekohe, Auckland Region, New Zealand", AddressLookupStatus.Found)]
    [InlineData("Manukau", null, "Auckland", null, "Manukau, New Zealand", AddressLookupStatus.Found)]
    [InlineData(
        "Hamilton",
        "Waikato",
        "Hamilton City",
        null,
        "Hamilton, New Zealand",
        AddressLookupStatus.OutsideServiceArea)]
    public async Task LocateAsync_AucklandSuburbsAreAcceptedAndHamiltonIsRejected(
        string suburb,
        string? region,
        string? county,
        string? regionCode,
        string address,
        AddressLookupStatus expectedStatus)
    {
        var content = JsonSerializer.Serialize(new
        {
            features = new[]
            {
                new
                {
                    properties = new
                    {
                        country_a = "NZ",
                        region,
                        county,
                        region_a = regionCode,
                        locality = suburb
                    },
                    geometry = new { coordinates = new[] { 174.9, -36.8 } }
                }
            }
        });
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, content);

        var result = await CreateGeocoder(handler).LocateAsync(
            address,
            "Auckland",
            CancellationToken.None);

        Assert.Equal(expectedStatus, result.Status);
    }

    [Fact]
    public async Task LocateAsync_LocatedAddressOutsideNewZealand_ReturnsOutsideServiceArea()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """
            {
              "features": [
                {
                  "properties": {
                    "country": "Australia", "country_a": "AU", "region": "Queensland", "region_a": "AU",
                    "locality": "Brisbane"
                  },
                  "geometry": { "coordinates": [153.0251, -27.4698] }
                }
              ]
            }
            """);

        var result = await CreateGeocoder(handler).LocateAsync(
            "1 Queen Street, Brisbane",
            "Auckland",
            CancellationToken.None);

        Assert.Equal(AddressLookupStatus.OutsideServiceArea, result.Status);
    }

    [Fact]
    public async Task LocateAsync_NoResults_ReturnsNotFound()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """{"features":[]}""");

        var result = await CreateGeocoder(handler).LocateAsync(
            "unknown address",
            "Auckland",
            CancellationToken.None);

        Assert.Equal(AddressLookupStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task SuggestAsync_ReturnsOnlyNewZealandAddressesInTheAucklandRegion()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """
            {
              "features": [
                {
                  "properties": {
                    "country_a": "NZ", "region": "Auckland Region", "locality": "Warkworth",
                    "label": "14 Queen Street, Warkworth, Auckland Region, New Zealand"
                  },
                  "geometry": { "coordinates": [174.6602, -36.3981] }
                },
                {
                  "properties": {
                    "country_a": "NZ", "region": "Auckland", "locality": "Pukekohe",
                    "label": "3 King Street, Pukekohe, Auckland, New Zealand"
                  },
                  "geometry": { "coordinates": [174.9054, -37.2032] }
                },
                {
                  "properties": {
                    "country_a": "NZ", "region": "Auckland Region", "locality": "Waiheke Island",
                    "label": "8 Ocean View Road, Waiheke Island, Auckland Region, New Zealand"
                  },
                  "geometry": { "coordinates": [175.046, -36.787] }
                },
                {
                  "properties": {
                    "country_a": "NZ", "region_a": "AU", "locality": "New Lynn",
                    "label": "New World New Lynn, New Lynn, AU, New Zealand"
                  },
                  "geometry": { "coordinates": [174.683, -36.909] }
                },
                {
                  "properties": {
                    "country_a": "NZ", "region": "Northland", "locality": "Whangarei",
                    "label": "1 Bank Street, Whangarei, Northland, New Zealand"
                  },
                  "geometry": { "coordinates": [174.3237, -35.7275] }
                },
                {
                  "properties": {
                    "country_a": "AU", "region": "Auckland Region", "locality": "Auckland",
                    "label": "1 Queen Street, Auckland, Australia"
                  },
                  "geometry": { "coordinates": [153.0251, -27.4698] }
                }
              ]
            }
            """);

        var suggestions = await CreateGeocoder(handler).SuggestAsync(
            "Warkworth",
            "Auckland",
            CancellationToken.None);

        Assert.Equal(
            [
                "14 Queen Street, Warkworth, Auckland Region, New Zealand",
                "3 King Street, Pukekohe, Auckland, New Zealand",
                "8 Ocean View Road, Waiheke Island, Auckland Region, New Zealand",
                "New World New Lynn, New Lynn, AU, New Zealand"
            ],
            suggestions.Select(suggestion => suggestion.Label));
        Assert.Contains("autocomplete?text=Warkworth", handler.RequestUri);
        Assert.Contains("boundary.country=NZL", handler.RequestUri);
        Assert.Contains("api_key=test-api-key", handler.RequestUri);
        Assert.Empty(handler.AuthorizationValues);
    }

    [Fact]
    public async Task SuggestAsync_ServiceReturnsError_ThrowsGeocodingUnavailable()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.ServiceUnavailable, "{}");

        await Assert.ThrowsAsync<GeocodingUnavailableException>(() =>
            CreateGeocoder(handler).SuggestAsync("Auckland", "Auckland", CancellationToken.None));

        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task LocateAsync_ServiceReturnsError_ThrowsGeocodingUnavailable()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.TooManyRequests, "{}");

        await Assert.ThrowsAsync<GeocodingUnavailableException>(() =>
            CreateGeocoder(handler).LocateAsync("Auckland", "Auckland", CancellationToken.None));

        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LocateAsync_ServerError_RetriesAndUsesSuccessfulResponse()
    {
        var handler = new SequentialHttpMessageHandler(
            (HttpStatusCode.ServiceUnavailable, "{}"),
            (HttpStatusCode.OK, """
                {
                  "features": [
                    {
                      "properties": { "country_a": "NZ", "region": "Auckland", "locality": "Auckland Central" },
                      "geometry": { "coordinates": [174.7633, -36.8485] }
                    }
                  ]
                }
                """));

        var result = await CreateGeocoder(handler).LocateAsync(
            "12 Queen Street, Auckland",
            "Auckland",
            CancellationToken.None);

        Assert.Equal(AddressLookupStatus.Found, result.Status);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task LocateAsync_ApiKeyIsMissing_ThrowsGeocodingUnavailableWithoutRequest()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK, """{"features":[]}""");

        await Assert.ThrowsAsync<GeocodingUnavailableException>(() =>
            CreateGeocoder(handler, string.Empty).LocateAsync("Auckland", "Auckland", CancellationToken.None));

        Assert.Null(handler.RequestUri);
    }

    private static OpenRouteServiceGeocoder CreateGeocoder(
        HttpMessageHandler handler,
        string apiKey = "test-api-key") =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.heigit.org/pelias/v1/") },
            Options.Create(new OpenRouteServiceOptions { ApiKey = apiKey }),
            NullLogger<OpenRouteServiceGeocoder>.Instance);

    private sealed class RecordingHttpMessageHandler(HttpStatusCode statusCode, string content)
        : HttpMessageHandler
    {
        public string? RequestUri { get; private set; }
        public int RequestCount { get; private set; }
        public IEnumerable<string> AuthorizationValues { get; private set; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestUri = request.RequestUri?.OriginalString;
            AuthorizationValues = request.Headers.TryGetValues("Authorization", out var values)
                ? values
                : [];
            return Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content)
            });
        }
    }

    private sealed class SequentialHttpMessageHandler(
        params (HttpStatusCode StatusCode, string Content)[] responses) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode StatusCode, string Content)> _responses = new(responses);

        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            var (statusCode, content) = _responses.Dequeue();
            return Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content)
            });
        }
    }
}
