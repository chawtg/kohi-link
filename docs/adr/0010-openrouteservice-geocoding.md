# ADR-0010: OpenRouteService geocoding

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Tech lead (project owner)
- **Related:** ADR-0003 (zero-cost hosting and services), ADR-0005 (OpenRouteService planning adapter), US-005 (book a pickup)
- **Supersedes:** The geocoding-provider selection follow-up in ADR-0003

## Context

US-005 requires the API to locate a pickup address, reject addresses outside
Auckland, and save the resulting coordinates. ADR-0003 deferred the geocoding
provider choice pending a spike. The product owner selected OpenRouteService
for this implementation.

## Decision

- Use the HeiGIT-hosted Pelias search API
  (`https://api.heigit.org/pelias/v1/search`) through the `IAddressGeocoder`
  application port and an Infrastructure adapter.
- Send the API key as the `api_key` query parameter required by the endpoint.
- Keep the API key in the `Geocoding__OpenRouteService__ApiKey` environment
  variable or a platform secret; never commit it.
- Inspect returned candidates for the configured Auckland region. Searches
  are not restricted to New Zealand so a located address elsewhere can be
  distinguished from an address the provider cannot locate. Save the selected
  coordinates and suburb with the booking.
- Do not save a booking when the address is not found or is outside Auckland.
- Return a service-unavailable response when OpenRouteService is unavailable;
  do not treat an upstream outage as an invalid address or save unverified
  coordinates.
- Persist configured slot names on bookings and snapshot each selected size
  preset's name and dimensions on its booking item.

## Consequences

- The provider can be replaced without changing the booking use case.
- Booking creation requires a configured OpenRouteService key and a successful
  geocoding response.
- Local Docker Compose reads `ORS_API_KEY` from the environment and passes it
  to the API; starting without a key leaves booking submission unavailable.
- Address lookups consume the provider's quota. Invalid booking input is
  rejected before a geocoding request is sent.
- The Auckland match depends on location metadata returned by the provider;
  ambiguous or incomplete metadata is rejected rather than accepted without
  verification.

## Follow-ups

- Complete the geocoding quota/cache spike before enabling the live demo.
- Review NFR-8's requirement that bookings still work during geocoding outages:
  US-005 requires successful geocoding before creation, so the current API
  returns 503 when no verified coordinates can be obtained.
