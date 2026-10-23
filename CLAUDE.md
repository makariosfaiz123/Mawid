# Mawid (موعد) — Rules for Claude Code

Mawid is an online appointment-booking platform for small businesses (salons, barbers, clinics, tutoring centers, sports courts). It is a **portfolio / CV project**: it must look and behave like production software while running on **free-tier infrastructure with no credit card**.

Read in this order before coding: `docs/spec/00-overview.md` → `DECISIONS.md` → the spec file for your current step → `PROGRESS.md`.

## Fixed stack (do not substitute)
- **Backend:** .NET 10, ASP.NET Core Controllers, **Onion architecture**, EF Core 10 + **SQL Server**, ASP.NET Core Identity + JWT, FluentValidation, SignalR, Serilog, NodaTime (time zones only), built-in OpenAPI + Scalar.
- **Frontend (later phases):** Next.js App Router + TypeScript, Tailwind, shadcn/ui, TanStack Query, React Hook Form + Zod, next-intl (Arabic default, RTL), light GSAP.
- **Infra:** Docker Compose locally. Production: API + SQL Server on MonsterASP.NET free plan, frontend on Vercel Hobby, GitHub Actions for CI and scheduled triggers.

**Banned:** MediatR, AutoMapper, FluentAssertions, MassTransit (commercial licensing), Hangfire, Redis, Moq, microservices, anything that needs a process running 24/7. Tests use xUnit + Shouldly + NSubstitute + Testcontainers.

## Onion rules (dependencies point inward only)
| Project | Contains | May reference |
|---|---|---|
| `Mawid.Domain` | entities, enums, value objects, `SlotCalculator`, repository interfaces | NodaTime only |
| `Mawid.Application` | use-case services, DTOs, validators, `Result<T>`, ports (`IEmailSender`, `IRealtimeNotifier`, `IIdentityService`, `ITokenService`, `IManageTokenService`) | Domain, FluentValidation |
| `Mawid.Infrastructure` | EF Core, migrations, repositories, Identity, JWT, Brevo/Fake email, outbox dispatcher, seeding | Application (+ Domain) |
| `Mawid.Api` | `Program.cs` (composition root), controllers, hubs, middleware | all of the above |

An architecture test must fail the build if Domain or Application reference EF Core, ASP.NET Core, or Infrastructure.

## Code conventions
- File-scoped namespaces, nullable enabled, `sealed` by default, `record` for DTOs, `CancellationToken` on every async method.
- Expected failures use `Result<T>` with a stable error `code` (see `docs/spec/04-api.md`). Exceptions are for unexpected errors only.
- Controllers are thin: validate → call an Application service → map `Result` to ProblemDetails. No business logic in controllers or in EF configurations.
- Never use `DateTime.Now/UtcNow`; inject `TimeProvider`. All stored times are UTC and end with `Utc`. Business-local conversions use NodaTime inside Domain.
- IDs: `Guid.CreateVersion7()` generated in code. Money: `decimal(10,2)`. All strings `nvarchar` (Arabic content).
- Manual mapping (`ToDto()` extension methods). Never return EF entities from the API.
- Multi-tenancy: every owner query is scoped by the current owner's `BusinessId`, resolved server-side. Never accept a `BusinessId` from the client. A child id belonging to another business returns 404, not 403.
- No `Task.Run` fire-and-forget, no `async void`, no `.Result` / `.Wait()`.
- Secrets only from environment/config, never in git. Mask phone/email in logs. Compare secrets with `CryptographicOperations.FixedTimeEquals`.
- Language: code, comments, commits, docs in English. UI strings through i18n (ar/en). API `title`/`detail` are English; clients localize using `code`.

## Workflow
1. Work through `PROGRESS.md` top to bottom. After each step: `dotnet build`, `dotnet test`, tick the box, commit (`feat:`, `test:`, `chore:`, `docs:`).
2. Do **not** ask the user about anything already decided in `DECISIONS.md`. If something is unspecified, pick the simplest option consistent with the spec, implement it, and add one line under **Assumptions made** in `DECISIONS.md`.
3. Stop and ask only when blocked: missing credentials/accounts, Docker unavailable, or a real contradiction in the spec.
4. If `docs/day0-results.md` exists, apply its findings (for example SignalR transport limits, how config is deployed).
5. When context is lost, resume with: read this file and `PROGRESS.md`, continue from the first unchecked step.

## Commands
```
dotnet build backend/Mawid.sln
dotnet test  backend/Mawid.sln
docker compose up --build        # API + SQL Server
```

## Backend Definition of Done
- [x] `dotnet build` and `dotnet test` green (unit + integration, including the 20-parallel double-booking test) — 331 tests; integration run on SQL Server LocalDB, 5 consecutive green runs, also from a fresh clone
- [ ] `docker compose up --build` from a clean clone starts SQL Server + API, migrates and seeds demo data — **NOT VERIFIED: Docker was unavailable.** Files are written; the identical publish output was run in Production mode against LocalDB with the compose environment and works
- [x] `scripts/smoke.ps1` and `scripts/smoke.sh` complete the full flow (register → business → service → staff → hours → availability → book → cancel) — both PASS against a local API
- [x] `docs/openapi.json` generated and committed; CI fails if it is stale — regenerate gives no diff (the CI workflow itself has not run on GitHub yet)
- [x] `/health` never touches the database — proven by a test with an unreachable database
- [x] README + 6 ADRs written (see `docs/spec/08-deployment-and-day0.md`)
- [x] `DECISIONS.md → Assumptions made` is up to date
