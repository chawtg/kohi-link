using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KohiLink.Infrastructure.Notifications;

public sealed class ResendEmailClient(
    HttpClient httpClient,
    IOptions<EmailNotificationOptions> options,
    ILogger<ResendEmailClient> logger)
{
    public async Task SendAsync(
        BookingStatusEmail email,
        string bookingReference,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ResendApiKey)
            || string.IsNullOrWhiteSpace(settings.FromEmail))
        {
            logger.LogError(
                "Booking status email for {BookingReference} was not sent because Resend is not configured.",
                bookingReference);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "emails")
        {
            Content = JsonContent.Create(new ResendEmailRequest(
                settings.FromEmail,
                [email.To],
                email.Subject,
                email.HtmlBody,
                email.TextBody))
        };
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", settings.ResendApiKey);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError(
                    "Resend rejected the booking status email for {BookingReference} with HTTP status {StatusCode}.",
                    bookingReference,
                    (int)response.StatusCode);
            }
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(
                exception,
                "Resend could not deliver the booking status email for {BookingReference}.",
                bookingReference);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                exception,
                "Resend timed out while delivering the booking status email for {BookingReference}.",
                bookingReference);
        }
    }

    private sealed record ResendEmailRequest(
        string From,
        IReadOnlyList<string> To,
        string Subject,
        string Html,
        string Text);
}
