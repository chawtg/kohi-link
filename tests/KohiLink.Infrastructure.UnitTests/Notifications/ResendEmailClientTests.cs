using System.Net;
using KohiLink.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.UnitTests.Notifications;

public sealed class ResendEmailClientTests
{
    [Fact]
    public async Task SendAsync_ProviderUnavailable_LogsFailureAndDoesNotThrow()
    {
        var handler = new RecordingHttpMessageHandler(HttpStatusCode.ServiceUnavailable);
        var logger = new RecordingLogger<ResendEmailClient>();
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.resend.com/")
        };
        var client = new ResendEmailClient(
            httpClient,
            Options.Create(new EmailNotificationOptions
            {
                ResendApiKey = "test-key",
                FromEmail = "pickup@example.com"
            }),
            logger);

        await client.SendAsync(
            new BookingStatusEmail(
                "customer@example.com",
                "Pickup status",
                "<p>Assigned</p>",
                "Assigned"),
            "KL-EMAIL001",
            CancellationToken.None);

        Assert.Equal(1, handler.CallCount);
        Assert.Contains("Bearer test-key", handler.Authorization);
        Assert.Contains(
            logger.Messages,
            message => message.Contains("HTTP status 503", StringComparison.Ordinal));
    }

    private sealed class RecordingHttpMessageHandler(HttpStatusCode statusCode)
        : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(statusCode));
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
