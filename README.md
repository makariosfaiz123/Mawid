# Mawid (موعد) — online appointment booking

[![CI](https://github.com/makariosfaiz123/Mawid/actions/workflows/ci.yml/badge.svg)](https://github.com/makariosfaiz123/Mawid/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![SQL Server](https://img.shields.io/badge/SQL%20Server-EF%20Core%2010-CC2927)
![License](https://img.shields.io/badge/license-portfolio-lightgrey)

Mawid gives every small business — salon, barber, clinic, tutoring centre, sports court — a public booking page where
customers see only **free** times and book in seconds, and a dashboard where the owner manages services, staff,
schedules and appointments. Double booking is prevented **by the database**, not by hope: two people can never hold the
same staff time, even under perfect concurrency.

![The landing page: a street of small shops under a sun that shows the next free time](docs/media/landing.jpg)

**Live demo:** <https://mawidbooking.vercel.app> ([book at the demo salon](https://mawidbooking.vercel.app/b/demo-salon)) ·
**[Watch the 50-second video](docs/media/demo.mp4)** · **API docs (Scalar):** <https://mawid-day0.runasp.net/docs> ·
**Demo owner:** `demo@mawid.app` / `Demo@12345` (public demo data; anyone can change it)

> Free-tier note: the production API runs on a free host that sleeps when idle. **The first request after a quiet
> period can take ~30 seconds** while the server wakes up. A keep-alive workflow pings `/health` a few times a day, and
> every client request that matters is idempotent so retries are safe.

| A customer books in under a minute | The owner's day, one column per staff member |
|---|---|
| <img src="docs/media/booking.gif" width="260" alt="Choosing a service, a day and a time, then confirming the booking on a phone"> | <img src="docs/media/schedule.jpg" width="620" alt="The appointments page of the dashboard with a day's bookings for three staff members"> |

## Features

- **Customers (no account):** pick service → staff or "any available" → day → time → details; confirmation email with a
  signed link to view or cancel (until the cutoff, default 4 h before).
- **Owners:** register, create one business (public page `/b/{slug}`), services (15–480 min in 15-min steps), staff with
  weekly hours (breaks = several intervals), time off, manual phone/walk-in bookings, mark completed / no-show, cancel
  with a reason, dashboard summary.
- **Correctness first:** database-enforced no-double-booking, DST-safe time handling (UTC storage, business-local
  display), per-phone limit (3 upcoming), idempotent booking retries, strict tenant isolation.
- **Real time:** slots disappear for other viewers as they are taken; owners get live appointment events (SignalR).
  Real time is an enhancement — every client works with REST alone.
- **Sleep-proof operations:** no always-on worker. Reminders (24 h before), email delivery retries and purges run in an
  idempotent endpoint that GitHub Actions triggers a few times a day.
- **Bilingual:** Arabic (default, right to left) and English pages, emails and error messages; light and dark themes.

## Tech stack

| Area | Choice |
|---|---|
| Backend | .NET 10, ASP.NET Core controllers, **Onion architecture**, EF Core 10 + **SQL Server** |
| Frontend | Next.js 16 App Router, React 19, TypeScript, Tailwind CSS 4, shadcn/ui, TanStack Query, React Hook Form + Zod, next-intl, API types generated from OpenAPI |
| Auth | ASP.NET Core Identity + JWT (15 min) + rotating refresh tokens with reuse detection; HMAC guest links |
| Validation / time | FluentValidation, NodaTime (time zones only) |
| Real time / docs / logs | SignalR, built-in OpenAPI + Scalar, Serilog |
| Email | Gmail API or Brevo HTTP API (fake sender in dev/tests), transactional **outbox** |
| Tests | xUnit, Shouldly, NSubstitute, Testcontainers (SQL Server), `WebApplicationFactory`; Playwright + axe |
| Infra | Docker Compose locally; MonsterASP.NET free plan (API + SQL Server), Vercel Hobby (frontend), GitHub Actions |

Deliberately **not** used: MediatR, AutoMapper, FluentAssertions, MassTransit, Hangfire, Redis, Moq (licensing or
"needs a process running 24/7"). See [`DECISIONS.md`](DECISIONS.md) and [`docs/adr/`](docs/adr).

## Architecture

```mermaid
flowchart LR
    subgraph Api["Mawid.Api (composition root)"]
        C[Controllers] --- H[SignalR hubs]
        C --- MW[Middleware: problem+json, rate limits, CORS]
    end
    subgraph App["Mawid.Application"]
        S["Use-case services<br/>Booking · Availability · Owner · Auth · Jobs"]
        P(["Ports: IEmailSender · IRealtimeNotifier ·<br/>IIdentityService · ITokenService · IManageTokenService"])
    end
    subgraph Dom["Mawid.Domain"]
        E["Entities · SlotCalculator · value objects ·<br/>repository interfaces"]
    end
    subgraph Inf["Mawid.Infrastructure"]
        EF[(EF Core / SQL Server)]
        ID[Identity + JWT]
        EM[Gmail / Brevo / Fake email + outbox dispatcher]
    end
    Api --> App --> Dom
    Inf --> App
    Api --> Inf
    EF -.implements.-> Dom
```

Dependencies point inward only; an architecture test fails the build if Domain or Application reference EF Core,
ASP.NET Core or Infrastructure.

```mermaid
flowchart LR
    B[Browser] --> V["Vercel (Next.js)"] --> A["API on MonsterASP.NET free<br/>ASP.NET Core in IIS + SQL Server"]
    G[GitHub Actions cron] -- "/health, a few times a day" --> A
    G -- "POST /internal/jobs/run, a few times a day" --> A
    A -- HTTPS --> Br[Gmail or Brevo email API]
```

### How double booking is prevented

A booking of duration *D* inserts *D/15* rows into `AppointmentSlots`, whose primary key is
`(StaffId, SlotStartUtc)`, in the **same** `SaveChanges` as the appointment and its email outbox row. A second booking
touching any of those 15-minute cells violates the key and is rejected by the database. Cancelling deletes the rows.
The availability calculator is a pure function (`SlotCalculator`) used both to show times and to re-check at booking time.

### Data model

```mermaid
erDiagram
    ApplicationUser ||--o| Business : owns
    Business ||--o{ Service : offers
    Business ||--o{ Staff : employs
    Staff }o--o{ Service : "StaffServices"
    Staff ||--o{ WorkingHour : "weekly intervals"
    Staff ||--o{ TimeOff : "whole days"
    Business ||--o{ Appointment : receives
    Staff ||--o{ Appointment : "assigned to"
    Service ||--o{ Appointment : "booked for"
    Appointment ||--|{ AppointmentSlot : "occupies (PK StaffId+SlotStartUtc)"
    Staff ||--o{ AppointmentSlot : "timeline cell"
    ApplicationUser ||--o{ RefreshToken : holds
    Appointment ||--o{ EmailOutbox : "notifies (no FK)"
```

## Run locally

Requirements: Docker Desktop (give it **≥ 2 GB RAM** — the SQL Server image needs it).

```bash
docker compose up --build
```

This starts SQL Server and the API, applies the migrations and seeds the demo salon **صالون النخبة**
(`/b/demo-salon`) with services, three staff members, hours, time off and sample appointments.
Everything has a development-only default; copy [`.env.example`](.env.example) to `.env` only to change something.

| What | Where |
|---|---|
| API | http://localhost:8080 |
| API reference (Scalar) | http://localhost:8080/docs |
| OpenAPI document | http://localhost:8080/openapi/v1.json |
| Liveness (no database) | http://localhost:8080/health |
| Demo owner | `demo@mawid.app` / `Demo@12345` |

Then start the website (Node.js 22.18 or newer) and open <http://localhost:3000>:

```bash
cd frontend
npm install
cp .env.example .env.local
npm run dev
```

Try it end to end (PowerShell or bash) with the smoke script, which registers an owner, configures a business, books and
cancels:

```powershell
./scripts/smoke.ps1 -ApiBaseUrl http://localhost:8080
```
```bash
API_BASE_URL=http://localhost:8080 ./scripts/smoke.sh
```

### Without Docker for the API

Run SQL Server any way you like (container, LocalDB, …), then:

```bash
export ConnectionStrings__Default="Server=localhost,1433;Database=Mawid;User Id=sa;Password=...;TrustServerCertificate=True;Encrypt=False"
dotnet run --project backend/src/Mawid.Api      # Development environment: dev-only secrets from appsettings.Development.json
```

## Run the tests

```bash
dotnet build backend/Mawid.sln
dotnet test  backend/Mawid.sln
```

- **Unit tests** (`Mawid.UnitTests`) need nothing: slot calculator incl. DST, phone normalization, validators, booking
  rules with in-memory fakes, token logic, email templates, architecture rules.
- **Integration tests** (`Mawid.IntegrationTests`) use a real SQL Server through **Testcontainers**
  (`mcr.microsoft.com/mssql/server:2022-latest`), so Docker must be running. To use an existing server instead (for
  example SQL Server LocalDB), set `MAWID_TEST_SQLSERVER` to a connection string *without* a database:

  ```powershell
  $env:MAWID_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true'
  ```
  Each test class gets its own throwaway database; the 20-parallel double-booking test is part of the suite.
- Running the integration tests also regenerates [`docs/openapi.json`](docs/openapi.json). CI fails if that file is stale:
  re-run the tests and commit the result whenever you change the API.

- **Website** (in `frontend/`): `npm run lint`, `npm run typecheck`, `npm test` and `npm run build`.
- **Browser tests** (Playwright, in `frontend/`): with the API on port 8080 and the site on port 3000, `npm run test:e2e`
  books, cancels, signs an owner in, watches a booking arrive live, and checks accessibility and horizontal overflow from
  320 to 1920 px. They create many shops, so start the API with `RateLimiting__Enabled=false` and never aim them at a
  real one. CI runs them against Docker Compose.

## Configuration

Environment variables use `__` for nesting (`Jwt__Key`). The API validates configuration at startup and fails with a
list of everything that is wrong. See [`.env.example`](.env.example) for every key; the important ones:

| Key | Purpose |
|---|---|
| `ConnectionStrings__Default` | SQL Server |
| `Jwt__Key`, `Security__ManageTokenKey`, `Jobs__Key` | secrets, ≥ 32 bytes each (never commit) |
| `Cors__AllowedOrigins__0` | frontend origin |
| `App__PublicWebBaseUrl` | base of the links in emails |
| `Email__Provider` | `Fake` (default), `Gmail` (+ `Gmail__ClientId`, `Gmail__ClientSecret`, `Gmail__RefreshToken`, `Gmail__SenderEmail`) or `Brevo` (+ `Brevo__ApiKey`, `Brevo__SenderEmail`) |
| `Features__RunMigrationsOnStartup`, `Features__SeedDemoData`, `Features__ExposeApiDocs` | feature flags |
| `Features__TrustForwardedHeaders` | `false` by default; turn on only behind a proxy that overwrites `X-Forwarded-*` |

**Production settings:** secrets are set only as environment variables in the host's panel. The `deploy-backend` workflow
ships an `appsettings.Production.json` with public values only (`scripts/write-production-settings.ps1`), and environment
variables override it. Rotating `Security__ManageTokenKey`
invalidates every outstanding guest "manage my appointment" link.

### Deploying

1. In the host's panel, set the secrets as environment variables (`ConnectionStrings__Default`, `Jwt__Key`,
   `Security__ManageTokenKey`, `Jobs__Key`, `Gmail__*`) and restart the application.
2. In the GitHub repository, add the secrets `WEBDEPLOY_PASSWORD` and `JOBS_KEY` (same value as `Jobs__Key`).
3. Run the **Deploy backend** workflow, first with `deploy` unticked (build and check only), then ticked.
4. Set the repository variable `API_BASE_URL` to start the keep-alive and scheduled-jobs workflows.
5. In Vercel, import the repository with **Root Directory** `frontend` and the environment variable
   `NEXT_PUBLIC_API_BASE_URL` (the API's address, no trailing slash). The website's own address is in
   `frontend/.env.production`.
6. Set the repository variable `WEB_ORIGIN` to the website's address (no trailing slash) and run **Deploy backend** again:
   it allows the website to call the API and puts that address in the emails.

## Operations

- `GET /health` — liveness, **never touches the database** (safe to ping every few minutes).
- `GET /health/ready` — checks database connectivity (do not use for pinging; it wakes the database).
- `POST /internal/jobs/run` (header `X-Job-Key`) — queues reminders, flushes the email outbox, purges old rows;
  idempotent and bounded to 25 s. Called by `.github/workflows/jobs.yml`.
- GitHub notes: scheduled workflows run far less often than asked. The schedules say hourly (jobs) and every 10 minutes
  (keep-alive), but on 2026-12-26/27 both ran every 3 to 8 hours. So a reminder arrives somewhat less than 24 hours ahead,
  and the API does sleep. Scheduled workflows in a public repository are also disabled after 60 days without repository
  activity (re-enable them or push a commit). An optional second pinger (e.g. UptimeRobot) is a good backup.
- Logs: console + `logs/mawid-.log` (7 days, 10 MB each); phone numbers and emails are masked, tokens and passwords never logged.

## Project structure

```
mawid/
├── PROGRESS.md  DECISIONS.md  README.md
├── docs/            spec/ (product & technical spec) · adr/ (6 decision records) · api-overview.md · openapi.json · media/
├── frontend/        Next.js website · e2e/ (Playwright)
├── backend/
│   ├── src/         Mawid.Domain · Mawid.Application · Mawid.Infrastructure · Mawid.Api
│   ├── tests/       Mawid.UnitTests · Mawid.IntegrationTests
│   └── Dockerfile
├── scripts/         smoke.ps1 · smoke.sh · publish.ps1 · write-production-settings.ps1
├── .github/workflows/  ci · keepalive · jobs · deploy-backend
└── docker-compose.yml  .env.example
```

## API overview

See [`docs/api-overview.md`](docs/api-overview.md) for the endpoint map, error codes and conventions, and the Scalar UI
at `/docs` for the interactive reference.

## Roadmap

- [x] Backend: booking engine, owner management, auth, email outbox, jobs, SignalR, tests, CI
- [x] Day-0 hosting spike (prove the free host runs the design) and first deployment
- [x] Frontend F0–F1: landing page, booking flow with live times, manage/cancel page (Arabic/RTL and English)
- [x] Frontend F2–F3: owner sign-in with httpOnly cookies, shop setup, services, staff, hours, time off, settings, QR poster
- [x] Frontend F4–F5: live appointment calendar, manual bookings, accessibility, SEO, browser tests
- [x] Frontend F6: website live on Vercel
- [ ] Phase 2: payments/deposits (Paymob), staff logins, customer accounts, SMS/WhatsApp, recurring bookings, branches
