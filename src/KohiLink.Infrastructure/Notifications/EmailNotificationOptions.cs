namespace KohiLink.Infrastructure.Notifications;

public sealed class EmailNotificationOptions
{
    public const string SectionName = "EmailNotifications";

    public string ResendApiKey { get; set; } = string.Empty;
    public string FromEmail { get; set; } = string.Empty;
    public string FrontendBaseUrl { get; set; } = string.Empty;
}

public sealed record BookingStatusEmail(
    string To,
    string Subject,
    string HtmlBody,
    string TextBody);
