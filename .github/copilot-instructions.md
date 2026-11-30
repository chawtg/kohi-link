# KohiLink – Copilot repository instructions

KohiLink is a smart delivery **pickup and route planning platform** for a single logistics company (think Sevenseas), Auckland only. It is a personal portfolio project: the goal is to demonstrate real-world C#/.NET engineering practice to a technical hiring manager. Code quality, structure, tests and documentation matter as much as features.

## Working style (important)
- The repo owner is the tech lead; act as a **mentor**. If a request, requirement or design is wrong, unreasonable or contradicts the docs, say so and propose a better option before implementing. Never silently "make it work".
- Read the relevant files in `/docs` (requirements, ADRs, ERD) before changing behaviour. If code and docs disagree, flag it. Do not invent requirements.
- Prefer small, reviewable changes tied to one GitHub issue (user story). Reference the issue (`Closes #n`) in PRs.
- Project documents stay at **version 1.0** until finalised. Do not bump version numbers for small edits.

## Users and roles
- **Customer** – self-registers, books pickups, waits for collection, can cancel.
- **Driver** – uses a mobile-friendly **PWA** (not native) to follow route stops, collect items, upload proof photos.
- **Coordinator** – logistics staff; plans routes in batch, **approves** suggested routes, assigns/reassigns stops, cancels failed bookings.

## Domain rules (source of truth is `/docs/requirements`; these are the key ones)
- Pickups are parcels and small freight. Max **30 kg per item**. Size is chosen from **fixed presets** (length × width × height in cm), not free entry. Max **20 items per booking**.
- Service area: **Auckland only**; customers can only choose an Auckland area.
- Bookings must be made **at least 48 hours ahead**. Customers can cancel up to **48 h before the driver starts the stop**.
- Collection window 09:00–17:00. Customers choose **one of two broad slots** (morning 09:00–13:00, afternoon 13:00–17:00) and receive an **ETA window** on the day (ADR-0006).
- **One route per driver per day** in v1 (no multiple trips, no depot return).
- Do **not** model per-stop service time in route planning. Do **not** compute or show kilometre distances in v1 – show travel time and waiting time only.
- Route planning uses the **OpenRouteService (ORS) optimization API** (VROOM) behind an adapter interface (ADR-0005). ORS limits: max **3 vehicles per request**, 500 requests/day quota, unassigned jobs come back **without a reason** (we must derive/report reasons ourselves). Never call ORS directly from Domain/Application code; only through the planning port.
- Notifications are **email only** (no SMS).
- Booking status lifecycle: customers may cancel `Rescheduled` bookings under the 48 h rule; coordinators may cancel `Failed` bookings (customers cannot); no coordinator-side reschedule (coordinator cancels, customer rebooks); reassigning a stop to another route keeps status `Assigned` and adds a history note.
- Proof photos are retained **30 days** only.
- Out of scope for v1: priority pickups, recording actual item count/weight, depot handoff confirmation, multi-company, SMS, offline driver support (deferred), native apps.
- Demo scale: about **30 pickups/day, 3 drivers**. Running cost must stay **zero** unless an ADR says otherwise.

## Architecture and structure
Follow a conventional, layered .NET solution (Clean Architecture style). Dependencies point inward only.

```
src/
  KohiLink.Domain/          entities, value objects, enums, domain rules (no dependencies)
  KohiLink.Application/     use cases (commands/queries), DTOs, validators, ports (interfaces)
  KohiLink.Infrastructure/  EF Core, ORS adapter, email, storage, identity
  KohiLink.Api/             ASP.NET Core Web API, composition root, middleware
web/                        driver/customer/coordinator PWA
tests/                      KohiLink.Domain.Tests, .Application.Tests, .Api.Tests (integration)
docs/                       requirements, architecture, ERD, ADRs, API spec
```
- Domain has no framework or infrastructure references. Application depends only on Domain. Infrastructure and Api depend on Application.
- Significant technical decisions need an ADR in `docs/adr/` (use the `new-adr` prompt). Never change an accepted ADR silently; supersede it with a new one.

## Coding standards (C#/.NET)
- Latest LTS .NET, C# with nullable reference types enabled, `ImplicitUsings` on, warnings as errors in CI.
- Async all the way, pass `CancellationToken`, no `.Result`/`.Wait()`.
- Constructor injection; no service locator; no static mutable state.
- Use `record` for DTOs and value objects, validate input with FluentValidation (or equivalent decided in an ADR), return `ProblemDetails` for errors.
- Time: inject `TimeProvider`; store UTC, convert to `Pacific/Auckland` only at the edges. Never use `DateTime.Now`.
- No secrets in code or git. Use user-secrets locally and environment variables / platform secrets in hosting.
- Follow `.editorconfig`. Keep methods small, names meaningful, no dead code, no commented-out code.
- Demonstrate All of the following guidelines and conventions:
  • Modularity and Encapsulation
  • Performance considerations
  • Commenting and Documentation with short and coincise necessary information
  • Indentation and Formatting
  • Naming Conventions

## Testing
- Every user story's acceptance criteria must map to at least one automated test.
- xUnit, FluentAssertions (or Shouldly), NSubstitute/Moq; integration tests with `WebApplicationFactory` and Testcontainers (PostgreSQL). Tests are deterministic: no real ORS or email calls; fake the ports.
- Test naming: `Method_Scenario_ExpectedResult`. Arrange/Act/Assert.

## Git, issues and PRs
- Each user story is a GitHub Issue with acceptance criteria as a checklist and epic + MoSCoW labels.
- Branches: `feature/<issue>-short-name`, `fix/<issue>-short-name`. Commits follow Conventional Commits (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`).
- A PR is done when: builds, tests pass, acceptance criteria are covered, docs/ADRs updated if behaviour or design changed, no new warnings.

## Do not
- Do not add libraries, services or paid infrastructure without an ADR and checking the zero-cost constraint. 
- Do not add the functionalities unless mentioned in docs/requirements folder.
- Do not bypass the adapter, add features outside the requirements, or change requirements documents unless asked.
- Do not store personal data in logs. Treat customer addresses and photos as personal information.
- Do not overengineer the implementation steps.
