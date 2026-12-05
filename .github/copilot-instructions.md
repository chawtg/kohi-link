# KohiLink: Copilot repository instructions

> Place this file at `.github/copilot-instructions.md`.
> Part A covers the whole repository and the .NET backend. Part B covers frontend UI work under `frontend/` (React, TypeScript, Vite, installable PWA).
> Sources: `README.md`, `functional-requirements.md` (FR), `non-functional-requirements.md` (NFR), `user-stories.md` (US), `/docs`.
> If these instructions disagree with `/docs/requirements`, the requirements win. Flag the difference.

## Contents

- **[Part A. Repository-wide rules and backend](#part-a-repository-wide-rules-and-backend)**
  - [A1. Project overview](#a1-project-overview)
  - [A2. Working style (important)](#a2-working-style-important)
  - [A3. Users and roles](#a3-users-and-roles)
  - [A4. Domain rules](#a4-domain-rules)
  - [A5. Architecture and structure](#a5-architecture-and-structure)
  - [A6. Coding standards (C#/.NET)](#a6-coding-standards-cnet)
  - [A7. Testing](#a7-testing)
  - [A8. Git, issues and PRs](#a8-git-issues-and-prs)
  - [A9. Do not](#a9-do-not)
- **[Part B. Frontend UI (`frontend/`)](#part-b-frontend-ui-frontend)**
  - [B1. Mission and golden rule](#b1-mission-and-golden-rule)
  - [B2. Product context](#b2-product-context)
  - [B3. Safe-change protocol (follow for every UI task)](#b3-safe-change-protocol-follow-for-every-ui-task)
  - [B4. Choosing the UI foundation (sophisticated, zero cost)](#b4-choosing-the-ui-foundation-sophisticated-zero-cost)
  - [B5. Visual design system](#b5-visual-design-system)
  - [B6. Navigation and page structure](#b6-navigation-and-page-structure)
  - [B7. Screen patterns](#b7-screen-patterns)
  - [B8. Dates, times and formats](#b8-dates-times-and-formats)
  - [B9. Accessibility (WCAG 2.2 AA, Lighthouse 90 or more)](#b9-accessibility-wcag-22-aa-lighthouse-90-or-more)
  - [B10. Performance and compatibility](#b10-performance-and-compatibility)
  - [B11. Privacy and data in the UI](#b11-privacy-and-data-in-the-ui)
  - [B12. Writing and microcopy](#b12-writing-and-microcopy)
  - [B13. Code conventions for UI work](#b13-code-conventions-for-ui-work)
  - [B14. Rollout order (small, reviewable PRs)](#b14-rollout-order-small-reviewable-prs)
  - [B15. Definition of done for every UI PR](#b15-definition-of-done-for-every-ui-pr)
  - [B16. When unsure](#b16-when-unsure)

---

## Part A. Repository-wide rules and backend

Part A applies to the whole repository. Part B adds rules for work under `frontend/`.

### A1. Project overview

KohiLink is a smart delivery **pickup and route planning platform** for a single logistics company (think Sevenseas), Auckland only. It is a personal portfolio project: the goal is to demonstrate real-world C#/.NET engineering practice to a technical hiring manager. Code quality, structure, tests and documentation matter as much as features.

### A2. Working style (important)

- The repo owner is the tech lead; act as a **mentor**. If a request, requirement or design is wrong, unreasonable or contradicts the docs, say so and propose a better option before implementing. Never silently "make it work".
- Read the relevant files in `/docs` (requirements, ADRs, ERD) before changing behaviour. If code and docs disagree, flag it. Do not invent requirements.
- Prefer small, reviewable changes tied to one GitHub issue (user story). Reference the issue (`Closes #n`) in PRs.
- Project documents stay at **version 1.0** until finalised. Do not bump version numbers for small edits.

### A3. Users and roles

- **Customer**: self-registers, books pickups, waits for collection, can cancel.
- **Driver**: uses a mobile-friendly **PWA** (not native) to follow route stops, collect items, upload proof photos.
- **Coordinator**: logistics staff; plans routes in batch, **approves** suggested routes, assigns and reassigns stops, cancels failed bookings.

### A4. Domain rules

The source of truth is `/docs/requirements`; these are the key rules.

- Pickups are parcels and small freight. Max **30 kg per item**. Size is chosen from **fixed presets** (length × width × height in cm), not free entry. Max **20 items per booking**.
- Service area: **Auckland only**; customers can only choose an Auckland area.
- Bookings must be made **at least 48 hours ahead**. Customers can cancel up to **48 h before the driver starts the stop**.
- Collection window 09:00–17:00. Customers choose **one of two broad slots** (morning 09:00–13:00, afternoon 13:00–17:00) and receive an **ETA window** on the day (ADR-0006).
- **One route per driver per day** in v1 (no multiple trips, no depot return).
- Do **not** model per-stop service time in route planning. Do **not** compute or show kilometre distances in v1; show travel time and waiting time only.
- Route planning uses the **OpenRouteService (ORS) optimization API** (VROOM) behind an adapter interface (ADR-0005). ORS limits: max **3 vehicles per request**, 500 requests/day quota, unassigned jobs come back **without a reason** (we must derive and report reasons ourselves). Never call ORS directly from Domain/Application code; only through the planning port.
- Notifications are **email only** (no SMS).
- Booking status lifecycle:
  - customers may cancel `Rescheduled` bookings under the 48 h rule
  - coordinators may cancel `Failed` bookings (customers cannot)
  - no coordinator-side reschedule (coordinator cancels, customer rebooks)
  - reassigning a stop to another route keeps status `Assigned` and adds a history note
- Proof photos are retained **30 days** only.
- Out of scope for v1: priority pickups, recording actual item count/weight, depot handoff confirmation, multi-company, SMS, offline driver support (deferred), native apps.
- Demo scale: about **30 pickups/day, 3 drivers**. Running cost must stay **zero** unless an ADR says otherwise.

### A5. Architecture and structure

Follow a conventional, layered .NET solution (Clean Architecture style). Dependencies point inward only.

```
src/
  KohiLink.Domain/          entities, value objects, enums, domain rules (no dependencies)
  KohiLink.Application/     use cases (commands/queries), DTOs, validators, ports (interfaces)
  KohiLink.Infrastructure/  EF Core, ORS adapter, email, storage, identity
  KohiLink.Api/             ASP.NET Core Web API, composition root, middleware
frontend/                   driver/customer/coordinator PWA (React, TypeScript, Vite)
tests/                      KohiLink.Domain.Tests, .Application.Tests, .Api.Tests (integration)
docs/                       requirements, architecture, ERD, ADRs, API spec
```

- Domain has no framework or infrastructure references. Application depends only on Domain. Infrastructure and Api depend on Application.
- Significant technical decisions need an ADR in `docs/adr/` (use the `new-adr` prompt). Never change an accepted ADR silently; supersede it with a new one.

### A6. Coding standards (C#/.NET)

- Latest LTS .NET, C# with nullable reference types enabled, `ImplicitUsings` on, warnings as errors in CI.
- Async all the way, pass `CancellationToken`, no `.Result` or `.Wait()`.
- Constructor injection; no service locator; no static mutable state.
- Use `record` for DTOs and value objects, validate input with FluentValidation (or equivalent decided in an ADR), return `ProblemDetails` for errors.
- Time: inject `TimeProvider`; store UTC, convert to `Pacific/Auckland` only at the edges. Never use `DateTime.Now`.
- No secrets in code or git. Use user-secrets locally and environment variables or platform secrets in hosting.
- Follow `.editorconfig`. Keep methods small, names meaningful, no dead code, no commented-out code.
- Demonstrate all of the following guidelines and conventions:
  - Modularity and encapsulation
  - Performance considerations
  - Commenting and documentation: short, concise, only where needed
  - Indentation and formatting
  - Naming conventions

### A7. Testing

- Every user story's acceptance criteria must map to at least one automated test.
- xUnit, FluentAssertions (or Shouldly), NSubstitute or Moq; integration tests with `WebApplicationFactory` and Testcontainers (PostgreSQL). Tests are deterministic: no real ORS or email calls; fake the ports.
- Test naming: `Method_Scenario_ExpectedResult`. Arrange/Act/Assert.
- Frontend tests follow Part B (B3, B13, B15).

### A8. Git, issues and PRs

- Each user story is a GitHub Issue with acceptance criteria as a checklist and epic + MoSCoW labels.
- Branches: `feature/<issue>-short-name`, `fix/<issue>-short-name`. Commits follow Conventional Commits (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`).
- A PR is done when: it builds, tests pass, acceptance criteria are covered, docs/ADRs are updated if behaviour or design changed, and there are no new warnings.

### A9. Do not

- Do not add libraries, services or paid infrastructure without an ADR and checking the zero-cost constraint. This includes frontend UI libraries.
- Do not add functionality unless it is mentioned in the `docs/requirements` folder.
- Do not bypass the adapter, add features outside the requirements, or change requirements documents unless asked.
- Do not store personal data in logs. Treat customer addresses and photos as personal information.
- Do not overengineer the implementation steps.

---

## Part B. Frontend UI (`frontend/`)

Part B applies to UI work. Part A still applies. If Part B seems to conflict with Part A, the domain rules and docs in Part A win.

### B1. Mission and golden rule

Improve the look, page layout, navigation and usability of KohiLink's web app. Today each role's features sit together on one page; split them into focused, routed pages (B6) without changing what the features do.

**Golden rule: UI changes must never change behaviour.** Presentation changes only. Do not alter business logic, API calls, validation rules, status transitions, authorisation checks or data shapes while restyling.

If a UI improvement seems to need a behaviour change, stop. Describe the change in the PR description and leave it for a separate, explicitly requested task.

Act as a mentor (Part A2). If a requested design conflicts with the requirements, accessibility rules or the zero-cost constraint, say so and propose an alternative before implementing.


### B2. Product context

KohiLink is a pickup booking and route planning platform for one logistics company in Auckland. There are three roles, and each sees only its own functions (FR-2).

| Role | Main device | Main jobs |
|---|---|---|
| Customer | Phone and desktop | Book a pickup, track status, cancel or reschedule, see the ETA window (US-005, 006, 007, 020, 021) |
| Coordinator | Desktop first, tablet OK | Review requests, manage fleet and shifts, suggest, edit and approve routes, handle same-day changes, view the dashboard (US-008 to 011, 016 to 019, 022, 023) |
| Driver | Phone only, one-handed, outdoors | See today's route, navigate to a stop, update status, record a failure reason, capture proof (US-012 to 015, 024) |

The design must feel **calm, trustworthy and operational**: a tool people use all day, not a marketing page.


### B3. Safe-change protocol (follow for every UI task)

1. **Read before editing.** Inspect the existing component, its props, its tests and where it is used. Check which UI libraries are already in `frontend/package.json`.
2. **Reuse what exists.** If a component library or design system is already in use, extend it. Do not add a second one.
3. **Keep contracts stable.** Do not rename or remove:
   - exported component names, props and their types
   - existing route paths (each keeps working, either as a page or as a redirect to its new page) and route guards
   - form field `name`, `id` and `htmlFor` values
   - `data-testid`, ARIA labels and roles that tests rely on
   - API client functions, hooks, query keys and request or response types
   - validation schemas and error messages that tests assert on
4. **Change one screen or shared component at a time** and keep each PR small. Reference the story, for example `US-006 restyle booking list`.
5. **Separate structure from skin.** Prefer changing styles, tokens and layout wrappers. Avoid rewriting component logic, state management or effects.
6. **Verify before finishing.** Run `npm run lint` and `npm test` in `frontend/`, or `./scripts/verify.sh`. Fix failures caused by your change. Never delete or weaken a test to make it pass. If a test breaks only because markup moved, update the selector and say so in the PR.
7. **No drive-by refactors.** No dependency upgrades or file moves unless the task asks for them.

#### Never touch while doing UI work
- The backend `src/` projects and the backend `tests/` folder, CI workflows or migrations.
- Accepted ADRs in `docs/adr/`. Never edit them; a new decision needs a new ADR that supersedes the old one (Part A5).
- Authentication, session and authorisation logic. Role-based navigation only hides links for convenience; server-side checks remain the real enforcement (FR-2, NFR-11). Do not remove route guards.
- Business rules. Collection hours, slots, lead time, service area, item and weight limits and lock-out values come from configuration (NFR-27). Never hard-code them in components. If the UI shows them, read them from the existing config or API source.


### B4. Choosing the UI foundation (sophisticated, zero cost)

Running cost must stay at NZ$0 (NFR-31). Use only free, open-source tools with no paid tiers and no auto-upgrades.

**ADR gate (Part A9):** the tools below are suggestions. If `frontend/package.json` does not already include them, propose an ADR first (use the `new-adr` prompt) covering cost, bundle size and accessibility. Do not install anything until it is accepted; until then, style with what the project already has.

**Preferred stack, if no UI library is already established:**
- **Tailwind CSS** for styling, driven by the design tokens in section B5.
- **Radix UI primitives** (or shadcn/ui components generated into the repo) for accessible dialogs, menus, tabs, selects, toasts and tooltips. This gives accessible behaviour (NFR-20) without a heavy, recognisable theme.
- **lucide-react** for icons, one icon set only.
- **Self-hosted variable fonts** via `@fontsource-variable/*`. Do not load fonts from third-party CDNs; this keeps the PWA fast on 4G and works offline once cached.

**Alternative:** if the project already uses MUI, Chakra, Ant Design or similar, keep it. Theme it with the tokens below instead of replacing it.

**Template selection rules.** Pick layouts, not canned themes:
- Coordinator: an **app shell** with a collapsible left sidebar, a top bar with page title and primary action, and a dense, scannable content area (tables, filters, side panels).
- Customer: a **light top-bar shell** with centred, narrow content (max about 960 px) and a guided, stepped booking form.
- Driver: a **mobile app shell** with a bottom tab bar, large cards and a sticky primary action.
- Do not use generic purchased or "admin dashboard" templates with unrelated widgets, stock hero banners or gradients on every surface. The single brand gradient allowed in B5 is the exception. Build from the roles and stories above.


### B5. Visual design system

Define tokens once, as CSS variables or the Tailwind theme, and use only tokens afterwards. No raw hex values or arbitrary pixel values inside components.

#### Colour
Auckland harbour inspired, restrained, and deliberately not the common cream-and-terracotta or neon-on-black looks. Treat these as starting values and verify every text and background pairing reaches at least **4.5:1** (3:1 for large text and UI boundaries) with a contrast checker (NFR-20).

| Token | Starting value | Use |
|---|---|---|
| `--color-ink` | `#14232F` | Primary text |
| `--color-surface` | `#FFFFFF` | Cards, panels |
| `--color-canvas` | `#F3F6F8` | Page background |
| `--color-brand` | `#0B6B74` | Primary actions, active navigation |
| `--color-brand-strong` | `#084F56` | Hover and pressed |
| `--color-line` | `#D5DDE3` | Borders and dividers |
| `--color-muted` | `#4F6272` | Secondary text |
| `--color-nav` | `#0F2A3A` | Navigation shell, brand panels (light text on it) |
| `--color-brand-soft` | `#E3F2F3` | Tinted backgrounds: icon tiles, active pill, selected rows |
| `--color-accent` | `#E8A33D` | Small highlights only: active indicator, next stop, progress |

Provide a dark theme only if it can be tested for contrast. Otherwise ship light only. Spend the visual boldness on the dark navigation shell and the route-line motif (see "Visual identity" below). Keep content areas calm so data stays readable.

#### Status colours (FR-25 lifecycle)
Always pair colour with a **text label and an icon**. Never rely on colour alone.

| Status | Meaning | Tone |
|---|---|---|
| Requested | Awaiting coordinator | Neutral grey-blue |
| Scheduled | Accepted, not yet assigned | Blue |
| Assigned | On a driver's route | Indigo |
| En route | Driver heading there | Amber |
| Collected | Success | Green |
| Failed | Needs a reason and follow-up | Red |
| Cancelled | Closed by customer or coordinator | Grey |
| Rescheduled | Awaiting coordinator accept | Purple |

Build **one** `StatusBadge` component and use it everywhere. Do not create per-screen variants.

#### Typography
- One or two self-hosted families. If two, make them clearly different, for example Inter Variable for UI text plus Bricolage Grotesque Variable for page titles only.
- A fixed type scale (for example 12, 14, 16, 20, 24, 32 px) with a minimum body size of 16 px on mobile.
- Line length under 80 characters in prose. Sentence case for all labels and headings.
- Avoid the generic tells: all-caps tracked eyebrow labels above every heading, one coloured word in a headline, `->` arrows appended to every link, and decorative numbering. Use numbers only for genuine sequences, such as booking steps.

#### Spacing, shape and elevation
- A 4 px base grid. Use spacing tokens only.
- Two corner radii at most (for example 6 px for controls, 12 px for cards).
- Cards use a 1 px border plus a soft shadow (`--shadow-card`). Overlays such as menus and dialogs use a stronger one (`--shadow-overlay`). Two shadow tokens only.
- Do not chop everything into identical rounded cards. Use tables, lists and plain sections where they suit the content.

#### Motion
- Motion answers a user action: expand, confirm, save, route updated.
- No scroll-triggered entrance animations and no hover effects on every card.
- Respect `prefers-reduced-motion` and keep transitions under 200 ms.


#### Visual identity (attractive, but calm and operational)
The interface must not look plain or like a default template. The signature idea is the **route line**: a line that links stops with round nodes. It fits the product (pickups and routes) and is used consistently instead of scattering unrelated decoration.

1. **Dark navigation shell.** Sidebar (coordinator), top bar (customer) and bottom tab bar (driver) use `--color-nav` with light text. The active item gets a `--color-brand-soft` pill or a short `--color-accent` indicator. Content sits on `--color-canvas`, so the shell frames it.
2. **Page header.** Every page has a header with a title, a one-line subtitle and the primary action. Landing pages may use **one** subtle brand gradient (`--color-nav` to `--color-brand`) with a faint route-line pattern as an `aria-hidden` inline SVG at low opacity. Use the gradient nowhere else.
3. **Route-line motif.** Use it only where the content really is a sequence: the driver's stop timeline, the booking status stepper (Requested, Scheduled, Assigned, En route, Collected), the route review list, and the sign-in brand panel.
4. **Depth and hierarchy.** Layer canvas, card and overlay surfaces with the two shadow tokens. Make the most important item on each page visibly larger or tinted (next pickup, next stop, items needing attention).
5. **Icons.** lucide-react only, at 20 or 24 px. Put icons in rounded `--color-brand-soft` tiles on stat cards, navigation, empty states and section headers.
6. **Illustrations.** Simple geometric inline SVG spot illustrations (parcel, van, map pin, route) in the brand palette for sign-in, empty states, "no access" and success screens. Mark them `aria-hidden`, keep each under about 5 KB, and use no stock images or external assets.
7. **Key screens.**
   - Sign-in and register: split layout, with a brand panel (gradient, route-line pattern, one-line promise) beside the form. On phones, the panel shrinks to a short header.
   - Customer home: a greeting using the signed-in name ("Kia ora, Aroha") and a prominent **next pickup** card with the status stepper and ETA window.
   - Coordinator Today: stat cards with icons for what needs attention, and route cards with a progress bar of completed stops.
   - Driver route: a progress header ("Stop 3 of 8"), the next stop as a large highlighted card, and a big **Navigate** button.
8. **People.** Show initials avatars in the account menu and on driver cards.
9. **Allowed motion.** Button press feedback, skeleton shimmer, a short transition when a status changes, expanding panels, and one reveal on page load. Everything respects `prefers-reduced-motion`.
10. **Display existing data only.** Visual features such as progress bars and counters must use data the app already has. Do not add API fields, requests or new calculations of business rules. If the data is not available, leave the element out.
11. **Honesty check.** Every decorative element must either carry information or reinforce the route-line identity. Remove anything that does neither.

### B6. Navigation and page structure

Each role's features currently live on one page. That is hard to scan and hard to use on a phone. Split each role into focused pages, with one primary task per page and a navigation shell around them. This is a layout change only: every feature keeps its existing components, hooks, API calls and behaviour.

#### Principles
- **One primary task per page.** A page has a clear title and one primary action.
- **At most 5 top-level navigation items per role.** Group related features instead of adding items.
- **Master and detail.** Lists link to a detail page (or a side panel on desktop) that holds the actions for that item. Do not put every action in every row.
- **Tabs only for closely related views of the same subject**, for example Vehicles and Drivers and shifts. Never use tabs to hide unrelated features.
- **Progressive disclosure.** Rare or secondary actions live on the detail page or in a menu, not in the main view.
- **Every page has a URL.** The browser back button works, a deep link works after sign-in, and filters, tabs and selected items live in the URL query string so a refresh keeps the view.
- **The landing page is the role's most-used page.** Primary tasks take at most 2 clicks or taps from it.
- **Nothing disappears.** Every feature that exists today stays reachable.
- **Always show where you are:** page title, active navigation item with `aria-current="page"`, and a breadcrumb or back button on detail pages.

#### Page maps
Paths are proposals. If the project already has routes or names for these, reuse them.

**Customer** (top bar; bottom tabs below 640 px)

| Page | Path | Contains | Story |
|---|---|---|---|
| My bookings (landing) | `/bookings` | List with status filter, status badge and ETA window per row, "New booking" primary action | US-006, 021 |
| New booking | `/bookings/new` | Stepped form: pickup details, items, review | US-005 |
| Booking detail | `/bookings/:id` | Status, ETA window, items, cancel and reschedule actions | US-007, 020, 021 |
| Account | `/account` | Profile, sign out | US-002 |

**Coordinator** (left sidebar; drawer below 1024 px)

| Page | Path | Contains | Story |
|---|---|---|---|
| Today (landing) | `/coordinator` | Dashboard: what needs attention, routes in progress | US-023 |
| Requests | `/coordinator/requests` | Filterable list, accept, side panel with manual assignment and status history | US-008, 011, 016 |
| Routes | `/coordinator/routes` | Tabs: Suggest, Review and approve, Same-day changes | US-017, 018, 019, 022 |
| Fleet | `/coordinator/fleet` | Tabs: Vehicles, Drivers and shifts (including creating driver accounts) | US-004, 009, 010 |
| Account | `/account` | Profile, sign out | US-002 |

**Driver** (bottom tab bar, phone only)

| Page | Path | Contains | Story |
|---|---|---|---|
| Today's route (landing) | `/driver` | Ordered stop list with status, next stop highlighted | US-012 |
| Stop detail | `/driver/stops/:id` | Address, notes, items, Navigate, next status action, failure reason, proof capture | US-013, 014, 015, 024 |
| Account | `/account` | Profile, sign out | US-002 |

#### Safe split procedure (move, don't rewrite)
1. **Inventory first.** In the PR, list every feature, component, hook, piece of state and API call on the role's current page, and the page it moves to. Make no code changes in this step.
2. **Find shared state.** Selected items, filters, auto-refresh and forms that span sections must keep working. Keep them in their existing hook, context or store, or move them into the URL. Do not duplicate fetches, rename query keys or change request shapes.
3. **Add the layout shell and routes** using the existing router, with a layout that renders the page through an outlet. The old route path keeps working as the landing page or as a redirect.
4. **Move existing section components into page files unchanged.** Cut, paste and import. No logic edits, no prop changes. Existing auto-refresh (FR-16) stays as it is; it now runs on the page that owns it.
5. **One page per PR.** Run lint and tests after each. Do not restyle in the same PR as the move.
6. **Add route smoke tests.** For each page: it renders for its role and is blocked for other roles. Route guards stay unchanged.
7. **Check feature parity** against the inventory before merging.

#### Navigation shell rules
- Drive every shell from one typed config (`navItems` with label, path, icon and allowed roles). Do not scatter links across components.
- Show the user's role and name in the account menu.
- Include a **skip to main content** link, and keep a logical focus order.
- Hide links the role cannot use, but never rely on hiding for security (FR-2, NFR-11).
- A route the role cannot access shows a clear "You don't have access to this page" screen with a link to the role's home.
- Sessions expire after 8 hours (NFR-10). An expired session returns to sign-in with a short explanation and returns to the page the user was on.
- Show an unsaved-changes warning before leaving a form page only if the existing form already tracks that state.

### B7. Screen patterns

#### Forms (booking, fleet, shifts, failure reason)
- One column, labels above fields, helper text for rules such as the 48-hour lead time, Auckland-only service area, 1 to 20 items and 30 kg per item. Display rule values from configuration.
- Break the booking form (US-005) into clear steps or sections: pickup details, items, review. Items use an add and remove list with size preset and weight.
- Validate inline on blur and on submit. Errors say what went wrong **and how to fix it** (FR-27, NFR-21). Link an error summary to the fields.
- Button labels are specific: "Book pickup", "Save changes", "Approve routes". Never "Submit".
- Disable a button only with a visible reason. Show a loading state on submit to prevent double submission.

#### Lists and tables
- Coordinator requests (US-008): filters for status, date and area at the top, sortable columns, sticky header, row actions, and a side panel for detail. On narrow screens, tables become stacked cards.
- Customer booking list (US-006) must handle 50 bookings within the 2 s target (NFR-2). Use pagination or virtualisation if it helps; do not change the API call to do so without being asked.
- Empty states say what the list is and offer the next action, for example "No bookings yet. Book a pickup."

#### Route planning (US-017 to 019)
- Show one route per driver per day (A4), with suggested routes for up to 3 drivers, capacity used versus vehicle limits, stop order, and planned arrival from travel time only. Do not show kilometre distances or time spent at stops (out of scope in v1).
- List unassigned pickups with the reason the backend provides. The routing service returns none, so the backend derives it (A4); never invent a reason in the UI.
- Make "Suggest routes" a clear primary action with visible progress. If route planning is unavailable or over quota, show a plain message and surface manual assignment (NFR-8, NFR-32). Do not retry in the UI beyond what exists.
- Editing and approving are separate steps. Approve needs a confirmation that states what drivers will see.
- Wherever map or route data appears, show the required attribution (NFR-33): openrouteservice and OpenStreetMap contributors.

#### Driver screens (NFR-19)
- Designed at **360 px width**. Every touch target is at least **44 x 44 px**, with spacing between destructive and primary actions.
- Show per stop: address, access notes, time slot, item count with sizes and weights, and the current status. Show only the driver's assigned stops (NFR-16).
- Status buttons show only the next valid action, never the whole lifecycle. Confirm "Failed" with a reason.
- High contrast for outdoor use, large type, no hover-dependent interaction.
- The app is an installable PWA. Do not break the manifest, service worker or icons.

#### Dashboard (US-023)
- Lead with what needs attention: unassigned pickups, failed pickups, routes in progress. Use a few clear numbers with labels, and a list or table underneath. Avoid decorative charts.

#### Feedback and states
- Every async view has loading (skeleton or spinner), empty, error and success states.
- Toasts confirm an action using the same verb as the button ("Booking cancelled"). Errors are never vague and never apologise.
- Cancelling or rejecting a pickup uses a confirmation dialog that names the booking and the consequence, for example the 48-hour rule.
- Show cancel and reschedule actions only where the lifecycle allows them (A4): customers can cancel `Rescheduled` bookings under the 48 h rule, only coordinators cancel `Failed` bookings, there is no coordinator reschedule, and reassigning a stop keeps status `Assigned` with a history note. Do not re-implement these rules in components; reflect what the existing API and status data expose.


### B8. Dates, times and formats

- Display all times in **NZ local time** with daylight saving handled by the existing date utility (NFR-23). Do not do manual UTC offsets in components.
- Slots are labelled **Morning 09:00 to 13:00** and **Afternoon 13:00 to 17:00**. Make clear that a slot is the expected start window, not a guarantee, and that the ETA window narrows it on the day.
- Use NZ address and phone formats and metric units: kg, cm (NFR-24).


### B9. Accessibility (WCAG 2.2 AA, Lighthouse 90 or more)

- Semantic HTML first: `nav`, `main`, `header`, `button`, `table`, `label`. ARIA only where native elements fall short.
- Every input has a visible label. Every icon-only button has an accessible name.
- Visible keyboard focus on every interactive element, with a 3:1 contrast focus ring. Dialogs trap focus and return it on close.
- Status, errors and toasts are announced with `aria-live`.
- Content works at 200% zoom and 320 px width without horizontal scrolling, except data tables that scroll inside their own container.
- Do not rely on colour, placement or hover alone to convey meaning.
- Respect `prefers-reduced-motion` and `prefers-color-scheme` where supported.


### B10. Performance and compatibility

- Targets: customer booking list within 2 s, driver route page within 3 s on simulated 4G (NFR-2).
- Code-split by role and route (`React.lazy`). Keep driver bundles small. Avoid heavy libraries for simple needs.
- Do not add video, photos or external embeds. Illustrations are inline SVG, each under about 5 KB (see B5). Optimise any other image.
- Support the latest 2 versions of Chrome, Edge, Firefox and Safari, plus Chrome on Android and Safari on iOS (NFR-22). Test safe-area insets on iOS for the bottom tab bar.
- No third-party trackers, fonts, scripts or CDNs.


### B11. Privacy and data in the UI

- Use synthetic seed data only in screenshots, stories, tests and examples (NFR-18). Never put real names, addresses or phone numbers in code or fixtures.
- Never render or log passwords or tokens. Proof photos are shown only to authorised users and only through the existing authorised endpoints (NFR-15).
- Show only the data a role is entitled to see (NFR-16).


### B12. Writing and microcopy

- Plain language, active voice, sentence case. Name things by what the user does, not how the system works.
- Keep the same word for an action across button, dialog and toast. Keep status names identical to FR-25.
- Errors: what happened, then how to fix it. Example: "Pickups need at least 48 hours' notice. Choose a date after Thursday 5 December." Use the real computed value, not a hard-coded one.
- Use New Zealand English spelling (for example "authorise", "organise", "colour").
- A te reo Māori greeting or place name is welcome where natural, but never replace functional labels with it.


### B13. Code conventions for UI work

- TypeScript strict. No `any` in new UI code. Type all props.
- Small, presentational components separate from data fetching. Put shared pieces (`AppShell`, `NavItem`, `StatusBadge`, `PageHeader`, `EmptyState`, `ConfirmDialog`, `FormField`) in a shared UI folder and reuse them.
- Style through tokens and utility classes or CSS modules, matching what the project already uses. Do not mix three styling approaches.
- No inline styles except for dynamic values. No `!important`.
- Mind CSS specificity so section, element and component rules do not cancel each other.
- Add or update component tests for any new shared component. Where practical, add a quick accessibility check (for example `jest-axe` or `vitest-axe`) if the project already has a test setup for it.
- Keep user-facing strings out of deep logic so they are easy to review.


### B14. Rollout order (small, reviewable PRs)

1. Inventory each role's current features and map them to target pages (B6). No code changes.
2. Tokens, fonts and global styles, with no layout changes.
3. Shared components: `StatusBadge`, buttons, form fields, dialogs, toasts, empty and error states.
4. Role app shells and navigation config.
5. Split pages, one page per PR, starting with the driver role (highest constraint: 360 px, 44 px targets), then customer, then coordinator. Move only; restyle afterwards.
6. Restyle each page with the design system.
7. Route planning review and dashboard polish.
8. Accessibility and performance pass: Lighthouse, keyboard walkthrough, 360 px and 200% zoom checks.

### B15. Definition of done for every UI PR

- [ ] Behaviour unchanged: no edits to logic, API, validation, auth or config values
- [ ] Existing tests pass, with no weakened or deleted assertions
- [ ] `npm run lint` and `npm test` pass (or `./scripts/verify.sh`)
- [ ] Existing route paths still work; props, form names and test IDs preserved
- [ ] Feature parity: every feature that existed before is still reachable and behaves the same (inventory ticked off in the PR)
- [ ] Each page has its own URL, the back button works and deep links work; primary tasks take at most 2 clicks or taps from the landing page
- [ ] Only design tokens used (no stray hex or pixel values)
- [ ] Keyboard-only walkthrough works, focus visible, contrast at least 4.5:1
- [ ] Checked at 360 px, tablet and desktop widths; targets at least 44 px on driver screens
- [ ] Loading, empty, error and success states present
- [ ] Status shown with label and icon as well as colour
- [ ] Times in NZ time, rule values read from configuration
- [ ] Attribution still shown wherever map or route data appears (NFR-33)
- [ ] No new paid service, CDN or tracker; bundle size not noticeably worse
- [ ] PR description lists the story IDs, screens touched, and before and after screenshots using synthetic data
- [ ] Branch name, Conventional Commit messages and `Closes #n` follow Part A8


### B16. When unsure

Ask in the PR or issue instead of guessing, and flag any conflict between code and docs (Part A2). Do not change a requirement, a business rule or a behaviour to make a design fit. Out of scope for v1: payments, live GPS tracking, SMS, offline driver mode, native apps, kilometre distances, time spent at stops. Do not add UI for them.
