# 01 — Architecture & Conventions

## Repository layout
```
mawid/
├── CLAUDE.md  PROGRESS.md  DECISIONS.md  README.md
├── docs/ (spec/, adr/, openapi.json, day0-results.md)
├── backend/
│   ├── Mawid.sln  global.json  Directory.Build.props  Directory.Packages.props  Dockerfile
│   ├── src/ Mawid.Domain  Mawid.Application  Mawid.Infrastructure  Mawid.Api
│   └── tests/ Mawid.UnitTests  Mawid.IntegrationTests
├── frontend/                  (later phases)
├── spikes/day0-api/           (throwaway, not in the solution)
├── scripts/ smoke.ps1  smoke.sh  publish.ps1
├── .github/workflows/ ci.yml  keepalive.yml  jobs.yml  deploy-backend.yml
└── docker-compose.yml  .env.example
```

## Layers
- **Domain** — `Business`, `Service`, `Staff`, `StaffService`, `WorkingHour`, `TimeOff`, `Appointment`, `AppointmentSlot`, `EmailOutboxMessage`, `RefreshToken` entities; enums; `SlotCalculator`; repository interfaces (`IBusinessRepository`, `IServiceRepository`, `IStaffRepository`, `IAppointmentRepository`, `IOutboxRepository`, `IUnitOfWork`). Entities guard their invariants with methods (`Cancel`, `Complete`, `MarkNoShow`), not public setters.
- **Application** — one service class per area with an interface (`IBookingService`, `IAvailabilityService`, …), request/response records, validators, `Result<T>`. Ports: `IEmailSender`, `IEmailTemplateRenderer`, `IRealtimeNotifier`, `IIdentityService` (register/login/password), `ITokenService` (JWT + refresh), `IManageTokenService`, `ICurrentUser`, `ICurrentBusinessAccessor`.
- **Infrastructure** — `MawidDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>`, `IEntityTypeConfiguration<T>` per entity, repositories, `SqlServerUniqueViolationDetector`, `BrevoEmailSender`, `FakeEmailSender`, `OutboxDispatcher`, `DemoDataSeeder`, `DatabaseInitializer` (migrate + seed by flags).
- **Api** — controllers, hubs, `ResultExtensions.ToActionResult()`, ProblemDetails factory, rate-limit policies, auth wiring, `Program.cs`.

## Packages (central versions in `Directory.Packages.props`; use latest stable compatible with .NET 10)
Runtime: `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore`, `FluentValidation` (+ DI extensions), `NodaTime`, `Serilog.AspNetCore`, `Serilog.Sinks.File`, `Microsoft.Extensions.Http.Resilience`.
Build/dev: `Microsoft.EntityFrameworkCore.Design`, `Microsoft.Extensions.ApiDescription.Server` (build-time OpenAPI doc).
Tests: `xunit`, `Shouldly`, `NSubstitute`, `Testcontainers.MsSql`, `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.TimeProvider.Testing`, `Microsoft.NET.Test.Sdk`, `coverlet.collector`.

## Build settings (`Directory.Build.props`)
`Nullable=enable`, `ImplicitUsings=enable`, `LangVersion=latest`, `AnalysisLevel=latest`, `TreatWarningsAsErrors=true` when `ContinuousIntegrationBuild=true`. Pin SDK in `global.json` (10.0.x, `rollForward: latestFeature`).
Runtime config for the API project (low RAM host): `ServerGarbageCollector=false`, `ConcurrentGarbageCollection=false`. Publish with `PublishReadyToRun=true` for `win-x64` (faster cold start) — validate in Day-0.

## Cross-cutting behavior
- **Result pattern:** `Result<T>` with `Error(Code, Message, ErrorKind)`; kinds map to HTTP status in one place (`ResultExtensions`).
- **ProblemDetails (RFC 9457):** every non-2xx response is `application/problem+json` with `type`, `title`, `status`, `detail`, `traceId`, `code`, and `errors` (validation: field → messages). Unhandled exceptions → 500 with no stack trace outside Development.
- **Validation:** FluentValidation validators in Application, invoked at the start of each service method (no MVC auto-validation magic); failures become `validation_failed`.
- **Rate limiting:** built-in middleware; policies in `docs/spec/04-api.md`; configurable (`RateLimiting__*`) so tests can relax or tighten them.
- **CORS:** origins from `Cors__AllowedOrigins__N`; allow any header and method; no credentials.
- **Forwarded headers:** ignored by default, because the production host gives the real client IP directly and passes client-sent `X-Forwarded-*` headers through (they could be spoofed to dodge rate limits). `Features__TrustForwardedHeaders=true` honours them (known proxies cleared) behind a proxy that overwrites them.
- **HTTPS:** the host terminates TLS; `UseHttpsRedirection` is disabled by default, enabled by `Features__HttpsRedirection=true`.
- **Logging:** Serilog to console + rolling file `logs/mawid-.log` (7 days, 10 MB cap, failure to write must never crash the app). Request logging at Information. **Never log** tokens, passwords, full phone numbers, or emails (mask: `+20101****678`, `a***@gmail.com`).
- **Versioning:** URL prefix `/api/v1`; no versioning library.
- **Middleware order:** Serilog request logging → (ForwardedHeaders) → ExceptionHandler → (HttpsRedirection) → CORS → RateLimiter → Authentication → Authorization → endpoints.

## Configuration keys (environment variables use `__`)
| Key | Purpose | Dev default |
|---|---|---|
| `ConnectionStrings__Default` | SQL Server | compose db |
| `Jwt__Key` | ≥ 32 bytes secret | dev-only value in `appsettings.Development.json` |
| `Jwt__Issuer`, `Jwt__Audience` | `mawid-api`, `mawid-web` | same |
| `Jwt__AccessTokenMinutes`, `Jwt__RefreshTokenDays` | 15, 7 | same |
| `Security__ManageTokenKey` | HMAC key for guest links | dev-only |
| `Jobs__Key` | shared secret for `/internal/jobs/run` | dev-only |
| `Cors__AllowedOrigins__0..` | frontend origins | `http://localhost:3000` |
| `App__PublicWebBaseUrl` | links in emails | `http://localhost:3000` |
| `Email__Provider` | `Brevo` or `Fake` | `Fake` |
| `Brevo__ApiKey`, `Brevo__SenderEmail`, `Brevo__SenderName` | Brevo | empty |
| `Features__RunMigrationsOnStartup` | apply migrations at boot | `true` |
| `Features__SeedDemoData` | seed demo business | `true` in dev, `false` default in prod |
| `Features__ExposeApiDocs` | Scalar + `/openapi/v1.json` | `true` |
| `Seed__DemoOwnerEmail`, `Seed__DemoOwnerPassword` | demo account | `demo@mawid.app` / `Demo@12345` (dev) |
| `RateLimiting__Enabled` | toggle | `true` |

Validate required keys at startup (fail fast with a clear message). Production secrets must be provided by environment or a generated `appsettings.Production.json` that is never committed.

## Dependency injection
Application services scoped; `TimeProvider.System` singleton; `IEmailSender` chosen by `Email__Provider`; Brevo client via `AddHttpClient` + standard resilience handler with a short timeout (10 s) because the host is slow and limited.
