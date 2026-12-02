using System.Net;
using System.Text;
using System.Text.Json;
using KohiLink.Application.Bookings;
using KohiLink.Application.Routing;
using KohiLink.Infrastructure.Bookings;
using KohiLink.Infrastructure.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.UnitTests.Routing;

public sealed class OrsRoutePlannerTests
{
    [Fact]
    public async Task PlanAsync_MapsTheRequestAndResponseWithoutSendingPickupDetails()
    {
        const string responseJson = """
            {
              "routes": [
                {
                  "vehicle": 2,
                  "duration": 900,
                  "waiting_time": 3700,
                  "steps": [
                    { "type": "start", "arrival": 32400 },
                    { "type": "job", "id": 7, "arrival": 36000, "waiting_time": 3700 }
                  ]
                }
              ],
              "unassigned": [{ "id": 8 }]
            }
            """;
        var handler = new RecordingHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            });
        var planner = CreatePlanner(handler);
        var input = new RoutePlanInput(
            new DateOnly(2026, 12, 15),
            [
                new RoutePlanPickup(7, Guid.NewGuid(), -36.8, 174.7, 2000, 8000, 32400, 46800),
                new RoutePlanPickup(8, Guid.NewGuid(), -36.9, 174.8, 3000, 9000, 46800, 61200)
            ],
            [
                new RoutePlanVehicle(1, "driver-1", Guid.NewGuid(), 100000, 1000000, 32400, 61200),
                new RoutePlanVehicle(2, "driver-2", Guid.NewGuid(), 200000, 2000000, 32400, 61200)
            ]);

        var result = await planner.PlanAsync(input, CancellationToken.None);

        Assert.Equal("secret-key", handler.Authorization);
        Assert.Equal(1, handler.CallCount);
        Assert.Contains("\"location\":[174.7,-36.8]", handler.RequestBody);
        Assert.Contains("\"capacity\":[200000,2000000]", handler.RequestBody);
        Assert.DoesNotContain("driver-1", handler.RequestBody);
        using var requestDocument = JsonDocument.Parse(handler.RequestBody);
        var jobs = requestDocument.RootElement.GetProperty("jobs");
        Assert.Equal(
            new[] { 32_400, 46_800 },
            jobs[0].GetProperty("time_windows")[0].EnumerateArray()
                .Select(value => value.GetInt32()));
        Assert.Equal(
            new[] { 46_800, 61_200 },
            jobs[1].GetProperty("time_windows")[0].EnumerateArray()
                .Select(value => value.GetInt32()));
        Assert.Equal(
            new[] { 32_400, 61_200 },
            requestDocument.RootElement.GetProperty("vehicles")[0]
                .GetProperty("time_window").EnumerateArray()
                .Select(value => value.GetInt32()));
        Assert.Single(result.Routes);
        Assert.Equal(2, result.Routes[0].VehicleId);
        Assert.Equal(32400, result.Routes[0].DepartureSeconds);
        Assert.Equal(3700, result.Routes[0].Stops[0].WaitingSeconds);
        Assert.Equal([8], result.UnassignedPickupIds);
    }

    [Fact]
    public async Task PlanAsync_QuotaResponse_ReportsUnavailableWithoutRetrying()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var planner = CreatePlanner(handler);

        var exception = await Assert.ThrowsAsync<RoutePlanningUnavailableException>(() =>
            planner.PlanAsync(
                ValidInput(),
                CancellationToken.None));

        Assert.Contains("daily quota", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task PlanAsync_MissingApiKey_DoesNotSendRequest()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK));
        var planner = CreatePlanner(handler, apiKey: string.Empty);

        await Assert.ThrowsAsync<RoutePlanningUnavailableException>(() =>
            planner.PlanAsync(
                ValidInput(),
                CancellationToken.None));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task PlanAsync_MoreThanThreeVehicles_FailsPreflightWithoutSendingRequest()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK));
        var planner = CreatePlanner(handler);
        var input = ValidInput();
        input = input with
        {
            Vehicles =
            [
                input.Vehicles[0],
                input.Vehicles[0] with { Id = 2 },
                input.Vehicles[0] with { Id = 3 },
                input.Vehicles[0] with { Id = 4 }
            ]
        };

        await Assert.ThrowsAsync<RoutePlanningUnavailableException>(() =>
            planner.PlanAsync(input, CancellationToken.None));

        Assert.Equal(0, handler.CallCount);
    }

    private static OrsRoutePlanner CreatePlanner(
        RecordingHttpMessageHandler handler,
        string apiKey = "secret-key") =>
        new(
            new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.heigit.org/vroom/v0")
            },
            Options.Create(new RoutePlannerOptions
            {
                DepotLatitude = -36.9,
                DepotLongitude = 174.82
            }),
            Options.Create(new OpenRouteServiceOptions { ApiKey = apiKey }),
            NullLogger<OrsRoutePlanner>.Instance);

    private static RoutePlanInput ValidInput() =>
        new(
            new DateOnly(2026, 12, 15),
            [new RoutePlanPickup(1, Guid.NewGuid(), -36.8, 174.7, 2000, 8000, 32400, 46800)],
            [new RoutePlanVehicle(1, "driver-1", Guid.NewGuid(), 100000, 1000000, 32400, 61200)]);

    private sealed class RecordingHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public string RequestBody { get; private set; } = string.Empty;
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            Authorization = request.Headers.GetValues("Authorization").Single();
            return responseFactory(request);
        }
    }
}
