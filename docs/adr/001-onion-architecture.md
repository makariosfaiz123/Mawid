# ADR-001: Onion architecture with ports in Application

**Status:** accepted

## Context
Mawid is a portfolio project that must read like production software and stay easy to test and to move between hosts
(SQL Server today, PostgreSQL if the free host fails). Booking correctness lives in rules (availability, windows, limits,
state machine) that should be testable without a database, a web server or a clock.

## Decision
Four projects with dependencies pointing inward only:

- `Mawid.Domain` — entities, enums, value objects, the pure `SlotCalculator`, repository interfaces. References NodaTime only.
- `Mawid.Application` — use-case services, DTOs, validators, `Result<T>`, and the **ports** (`IEmailSender`,
  `IRealtimeNotifier`, `IIdentityService`, `ITokenService`, `IManageTokenService`, …). References Domain and FluentValidation.
- `Mawid.Infrastructure` — EF Core, migrations, repositories, Identity/JWT, Brevo/fake email, outbox dispatcher, seeding.
- `Mawid.Api` — composition root, controllers, hubs, middleware.

Expected failures are `Result<T>` values with a stable error `code`; exceptions are for the unexpected. No MediatR or
AutoMapper: plain services and manual `ToDto()` mapping are enough. An architecture test fails the build if Domain or
Application reference EF Core, ASP.NET Core or Infrastructure.

## Consequences
- Business rules run in unit tests with in-memory fakes in milliseconds (the unit suite exercises the real booking service).
- Swapping SQL Server for PostgreSQL, or Brevo for another email API, touches Infrastructure only.
- More files and a little mapping boilerplate than a single-project app; the price of enforced boundaries.
- Persistence failures cross the boundary as two domain exceptions (`UniqueConstraintViolationException`,
  `ConcurrencyConflictException`) raised by the unit of work, so Application never sees EF types.
