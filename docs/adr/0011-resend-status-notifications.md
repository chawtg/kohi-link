# ADR-0011: Resend for booking status notifications

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** Tech lead (project owner)

## Context
US-025 requires email notifications after selected booking status changes. ADR-0003 permits Brevo or Resend behind an application notification interface but leaves the provider open. The project must retain its NZ$0 running-cost target.

## Decision
- Use Resend's HTTP API through `IBookingStatusNotificationService`; booking use cases do not depend on Resend.
- Send after the status and history have been saved. The HTTP client times out after 15 seconds. A rejected or unavailable email request is logged and does not undo the saved status.
- Do not add a queue or retry service in v1. A failed delivery is logged; a later status change is not required for the booking change to succeed.
- Configure `EmailNotifications__ResendApiKey`, `EmailNotifications__FromEmail`, and `EmailNotifications__FrontendBaseUrl` as environment variables. Do not commit provider credentials.
- For Assigned emails, derive the ETA window from the planned arrival, apply the configured 30-minute margin, and clip it to the booked slot in Auckland time. Include the slot even when no planned arrival is available.
- Failed emails include the recorded reason and link to the frontend, where the customer can sign in and reschedule.

## Consequences
- Positive: no provider-specific package or new running service, and status changes remain available during an email outage.
- Negative: there is no durable retry; the operational logs are the record of a failed delivery. An email outage lasting beyond the request means that notification is not delivered.
- Resend free-tier limits apply; verify current limits and the sender-domain setup when configuring a deployment.
