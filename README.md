# KohiLink

A logistics management platform for pickup booking, operations coordination and route optimisation in the Auckland region, New Zealand.

[![CI](https://github.com/chawtg/kohi-link/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/chawtg/kohi-link/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)


## Contents

- [Live demo](#live-demo)
- [The problem and the solution](#the-problem-and-the-solution)
- [Key features](#key-features)
- [Architecture overview](#architecture-overview)
- [Tech stack](#tech-stack)
- [Engineering practices](#engineering-practices)
- [Getting started](#getting-started)
- [Running tests](#running-tests)
- [Project structure](#project-structure)
- [Licence and contact](#licence-and-contact)

## Live demo

[Open the KohiLink demo](https://kohi-link-demo.pages.dev/). It uses
synthetic demo data, and the API may take a short time to wake after inactivity.

### Demo-only Coordinator access

- **Username:** `demo.admin@example.com`
- **Password:** `demo.admin`

This is a shared Coordinator account for the demo only. Anyone can modify
the demo data, and it may be reset. Do not enter real or personal information.
These credentials are intentionally public and must not be used for production
or any other account.

## The problem and the solution

Logistics companies need an efficient way to manage customer pickup requests while coordinating vehicle capacity, driver availability and pickup time windows. KohiLink addresses this challenge by bringing customer bookings, operational planning and driver updates together in one role-based application. It is currently designed to support logistics operations across the Auckland region, New Zealand.

Coordinators can organise pickup routes manually or request automated route suggestions. They can review, adjust and approve proposed routes before assigning them to drivers. The application follows the pickup rules and business requirements documented for the project.

## Key features

### Customers

- Create an account, sign in and manage pickup bookings.
- Request a pickup at least 48 hours ahead, with 1–20 items; each item must be
  within the documented 0.1–30 kg limit.
- Review booking details and status; cancel or reschedule when the 48-hour
  cutoff permits.
- Receive booking-status email notifications when email delivery is configured.

### Drivers

- Use the mobile-friendly, installable web app to view an assigned route and
  stop details.
- Update stop progress and record a reason for a failed pickup.


### Coordinators

- Review and accept customer requests; view a daily operations dashboard.
- Manage drivers, vehicles and shifts.
- Assign pickups manually or request route suggestions, then adjust and approve
  routes before they are sent to drivers.
- The documented operating rule is one route per driver per day. Pickup slots
  are targets rather than guaranteed arrival times, and the requirements model
  an ETA as a window.

## Architecture overview

The frontend calls an ASP.NET Core API. The API composes the Application and
Infrastructure layers; Application owns the use cases and business rules, while
Infrastructure implements persistence and external-service adapters. Route
planning is accessed through an application interface, keeping the external
HeiGIT VROOM service behind an adapter.

```mermaid
flowchart LR
    Browser["React / TypeScript PWA"] --> API["ASP.NET Core API"]
    API --> App["Application"]
    API --> Infra["Infrastructure"]
    App --> Domain["Domain"]
    Infra -. "implements application ports" .-> App
    Infra --> DB["PostgreSQL"]
    Infra --> Geo["OpenRouteService geocoding"]
    Infra --> VROOM["HeiGIT VROOM optimisation API"]
    Infra --> Email["Resend email API"]
```

The architecture overview document is explicitly an outline; this diagram
summarises the current project structure rather than claiming a complete
architecture specification.

## Tech stack

| Layer | Technology | Use |
|---|---|---|
| API and application | .NET 10, ASP.NET Core | HTTP endpoints, use cases and dependency injection |
| Domain | C# | Core booking, routing and business rules |
| Persistence | PostgreSQL 17, Entity Framework Core | Relational storage and migrations |
| Web client | React 19, TypeScript, Vite | Role-based customer, driver and coordinator screens |
| Progressive web app | `vite-plugin-pwa` | Installable web application; offline route workflows are not implemented |
| Route planning | HeiGIT VROOM through an infrastructure adapter | Route optimisation; OpenRouteService is used for address geocoding |
| Email | Resend | Booking-status email notifications |
| Testing | xUnit, Vitest, React Testing Library | Backend unit/integration and frontend component tests |
| Local development | Docker Compose | Starts PostgreSQL, API and frontend |


## Engineering practices

- Functional and non-functional requirements are documented separately from
  user stories and acceptance criteria.
- Issue templates, story files and the contribution guide describe a GitHub
  Issues/Projects workflow. A KohiLink Project exists but is private.
- Architecture decisions are recorded as ADRs. The repository also contains
  [Copilot coding guidance](.github/copilot-instructions.md).
- GitHub Actions runs backend restore/build/tests and frontend install/tests/
  build on the configured CI events. `scripts/verify.sh` provides a local
  verification script.
- Tests are separated into Domain, Application, Infrastructure and API
  integration projects; frontend tests use Vitest and React Testing Library.
  Infrastructure tests use PostgreSQL Testcontainers and require Docker.
- The frontend exposes a lint script, `npm run lint`, but neither the current
  CI workflow nor `scripts/verify.sh` invokes it.

## Getting started

### Prerequisites

- .NET 10 SDK
- Docker with Docker Compose
- Node.js 22 and npm (only needed to run the frontend outside Compose)
- An OpenRouteService API key for address geocoding when creating bookings
  (optional for starting the local stack)

### Run the full application with Docker Compose

```bash
git clone https://github.com/chawtg/kohi-link.git
cd kohi-link
docker compose up --build
```

The web app is at `http://localhost:5173`, the API at
`http://localhost:8080`, and PostgreSQL at `localhost:5432`. The API applies
database migrations at startup outside the Testing environment. Compose has
local-development database credentials in its configuration; do not reuse them
outside local development. The API key is optional for starting the stack but
is needed for address geocoding. To enable geocoding, set `ORS_API_KEY` in your
shell before starting Compose (for example,
`export ORS_API_KEY="your-openrouteservice-key"`); do not commit the key.

### Run the frontend on the host

In one terminal, start the database and API with Compose:

```bash
docker compose up --build db api
```

In another terminal, run the frontend:

```bash
cp frontend/.env.example frontend/.env.local
cd frontend
npm ci
npm run dev
```

The example sets `VITE_API_BASE_URL` to the local API. Frontend environment
variables are bundled into browser code; do not put secrets in `VITE_`
variables.

The Compose configuration passes `ORS_API_KEY` to
`Geocoding__OpenRouteService__ApiKey`. The frontend example file,
`frontend/.env.example`, contains only `VITE_API_BASE_URL`. Resend credentials
are not included; configure `EmailNotifications__ResendApiKey` and
`EmailNotifications__FromEmail` plus `EmailNotifications__FrontendBaseUrl`
through a local, untracked configuration if email delivery is needed. Never
commit API keys or secrets.

## Running tests

Run an individual backend test project from the repository root:

```bash
dotnet test tests/KohiLink.Domain.UnitTests/KohiLink.Domain.UnitTests.csproj
dotnet test tests/KohiLink.Application.UnitTests/KohiLink.Application.UnitTests.csproj
dotnet test tests/KohiLink.Infrastructure.UnitTests/KohiLink.Infrastructure.UnitTests.csproj
dotnet test tests/KohiLink.Api.IntegrationTests/KohiLink.Api.IntegrationTests.csproj
```

The Domain and Application projects exercise their respective rules and
use-cases. Infrastructure tests include PostgreSQL-backed persistence checks
using Testcontainers; Docker must be running. API integration tests exercise
the HTTP application. Frontend tests cover components and user-facing
navigation:

```bash
npm --prefix frontend test
```

To run the repository's combined restore, build, backend test, frontend test
and frontend build checks:

```bash
./scripts/verify.sh
```

The frontend lint command is `npm --prefix frontend run lint`; it is not part
of the current verification script or CI workflow.

## Project structure

```text
.
├── .github/                 CI workflow, issue/PR templates and Copilot guidance
├── frontend/                React, TypeScript, Vite app and frontend tests
├── scripts/                 Local verification script
├── src/
│   ├── KohiLink.Api/         ASP.NET Core endpoints and composition root
│   ├── KohiLink.Application/ Use cases and external-service interfaces
│   ├── KohiLink.Domain/      Core business model and rules
│   └── KohiLink.Infrastructure/ Persistence and external integrations
└── tests/                    Layered .NET unit and API integration tests
```

## Licence and contact

This repository uses a custom licence. Read [LICENSE](LICENSE) for the terms;
it is not a standard open-source licence. For project questions, use the
[GitHub repository](https://github.com/chawtg/kohi-link) or the
[maintainer's GitHub profile](https://github.com/chawtg).