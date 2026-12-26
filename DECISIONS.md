# DECISIONS

All decisions below are **approved by the owner**. Do not re-ask. Add anything you had to assume at the bottom.

## Product rules
| # | Rule | Value |
|---|---|---|
| 1 | Booking confirmation | Automatic (no owner approval) |
| 2 | Minimum notice before an online booking | 120 min (per-business setting `MinNoticeMinutes`) |
| 3 | Furthest booking in advance | 60 days (`MaxAdvanceDays`) |
| 4 | Customer cancellation allowed until | 240 min before start (`CancellationCutoffMinutes`) |
| 5 | "Any available staff" option | Yes; assign the least-loaded eligible staff member for that local day, ties by `SortOrder` then name |
| 6 | Statuses | `Confirmed`, `CancelledByCustomer`, `CancelledByOwner`, `Completed`, `NoShow` |
| 7 | Owner manual booking (phone/walk-in) | Yes; bypasses min-notice and max-advance, not working hours or conflicts |
| 8 | Business per owner | Exactly one; public page `/b/{slug}`; slug and time zone immutable after creation |
| 9 | Staff schedule | Weekly, several intervals per day (breaks = two intervals), plus whole-day time-off ranges |
| 10 | Service ↔ staff | Many-to-many |
| 11 | Customer data | Name + Egyptian mobile (normalized to `+20 1XXXXXXXXX`) + email (required online, optional for manual). Max **3 upcoming confirmed bookings per phone per business** |
| 12 | Currency | EGP, display only (no payments in MVP) |
| 13 | Slot grid | 15 minutes; service durations are multiples of 15 (15–480) |
| 14 | Customer accounts | None. Guests book and manage via a signed link |
| 15 | Staff logins | Not in MVP (staff are records managed by the owner) |
| 16 | Payments, email verification | Out of MVP. Password reset by email was added on 2026-12-26 (`05-auth-and-security.md`) |
| 17 | Languages | Arabic (default, RTL) + English |

## Technical decisions
| Area | Decision |
|---|---|
| Database | **SQL Server** (EF Core 10). Double-booking prevented by `AppointmentSlots` PK `(StaffId, SlotStartUtc)` — portable to PostgreSQL if hosting fails |
| Hosting | MonsterASP.NET free plan (API + MSSQL), Vercel Hobby (frontend). Fallback: Azure free tier, then PostgreSQL. Decided by the Day-0 spike |
| API style | REST `/api/v1`, Controllers, ProblemDetails with stable `code`, OpenAPI exported to `docs/openapi.json` |
| Auth | Identity + JWT (15 min) + rotating refresh token (7 days, hashed, reuse detection). Owner role only. Frontend keeps tokens in httpOnly cookies set by Next.js server |
| Guest manage link | `manageToken = HMAC-SHA256(key, appointmentId)`; link carries it in the URL **fragment**; sent as `X-Manage-Token` header |
| Time | UTC in DB; NodaTime (`DateTimeZone`) for business-local conversion; show times in the **business** time zone |
| Sleep-proof design | No always-on worker. Lazy correctness + email **outbox** + idempotent jobs triggered by GitHub Actions cron (`/internal/jobs/run`). `/health` never touches the DB. Real-time is an enhancement, not a dependency |
| Idempotency | `Idempotency-Key` header on booking (cold starts cause client retries) |
| Email | Brevo HTTP API (free plan cannot send SMTP from MonsterASP); Fake sender in dev/tests |
| Low memory | Host gives ~256 MB: workstation non-concurrent GC, no heavy libraries, no server-side caching |
| Tests | xUnit, Shouldly, NSubstitute, Testcontainers (SQL Server), `WebApplicationFactory`, `FakeTimeProvider` |

## Rejected (and why)
- **PostgreSQL first** — only as fallback; SQL Server is what the target job market uses.
- **Hangfire / hosted background services** — need an always-on process, free hosting sleeps.
- **Redis / caching** — memory and complexity; not needed at this scale.
- **MediatR / AutoMapper / FluentAssertions** — commercial licensing; plain services and manual mapping are enough.
- **Azure as primary** — needs a payment card; free SQL pauses after 1 hour idle and has a monthly compute cap.
- **Payments in MVP** — adds holds/webhooks; planned phase 2 (Paymob).

## Assumptions made
_One line each: decision — why._
- Slugs must already be lowercase; uppercase input is rejected (`validation_failed`) instead of silently normalized — the spec regex is lowercase-only and silent rewriting would surprise the owner.
- Public availability endpoints return empty days/slots for an inactive business (the page stays visible, booking returns `business_inactive`).
- Owner manual bookings bypass min-notice/max-advance entirely, so a booking at a past time inside working hours is accepted (useful to log a walk-in after the fact); working hours, time off and conflicts are still enforced.
- The guest manage token is verified (HMAC, no DB) before the appointment is loaded, so a wrong token yields `invalid_token` whether or not the appointment exists and reveals nothing about existence.
- A replayed `Idempotency-Key` with `staffId = null` ("any") matches the original even if a specific staff member was assigned; service, start time and phone must match exactly.
- When a booking would return `slot_taken` and an `Idempotency-Key` was sent, the key is re-checked first: a parallel twin request that just won the race is answered as a replay (200), not as a conflict.
- Time-off creation/deletion pushes `SlotsChanged` for at most the first 62 dates of the range (the longest range clients query).
- Outbox delivery is at-least-once: an immediate dispatch and a job run could in theory send the same message twice; claiming rows before sending would risk losing mail, which is worse.
- `ICurrentBusinessAccessor` returns the tracked `Business` entity (not just the id) so services can use its time zone and slug without a second lookup.
- Until Docker is available, SQL-Server-backed tests run against a SQL Server LocalDB instance via the `MAWID_TEST_SQLSERVER` environment variable; without it the tests start a Testcontainers SQL Server 2022 container as specified.
- The initial migration was verified on SQL Server 2025 (LocalDB). All `Guid` keys use `ValueGeneratedNever()` because ids are created in code (otherwise EF treats new children of a tracked parent as modified).
- Refresh-token rotation is a compare-and-set on `RevokedAtUtc` (concurrency token), so two parallel refreshes with the same token can never both succeed; the loser gets `refresh_token_invalid`. Because presenting an already-revoked token revokes the whole family (per spec), a benign double-submit can also end that session: the frontend BFF must serialize refresh calls.
- Lockout: the failed attempt that reaches the limit (5th) already answers `account_locked` (423), as ASP.NET's own sign-in does; unknown emails answer `invalid_credentials` with the same text as a wrong password.
- Every registered user gets the single `Owner` role and the JWT always carries `role=Owner`; there is no other role in the MVP.
- Brevo request shape (`POST /v3/smtp/email`, `api-key` header, `sender`/`to`/`subject`/`htmlContent`, 201 = sent) was checked against Brevo's API reference during B5. The free-plan daily sending limit could not be confirmed from that page and must be re-checked in the Day-0 spike.
- Email dates/times use built-in Arabic/English name tables (12-hour `ص/م` clock for Arabic, 24-hour for English, Western digits) instead of `ar-EG`/`en-GB` culture data, so output is identical on hosts without ICU.
- A reminder whose appointment is no longer `Confirmed` when it is about to be sent is marked sent without sending (not counted in `emailsSent`).
- API tests run the app in the `Testing` environment with every setting passed via `UseSetting`, so `appsettings.Development.json` (dev-only secrets) never leaks into tests. Kestrel/IIS body limits are asserted through their configuration because the in-process TestServer does not enforce them.
- Problem responses are written directly (`ProblemResult`) instead of through MVC content negotiation so the media type is always exactly `application/problem+json`; body-less error statuses (unknown route, wrong method, 415) get a problem body from `UseStatusCodePages`.
- A POST without a body/content type answers 415 `unsupported_media_type`; malformed JSON and bad query values answer 400 `validation_failed`. `payload_too_large` (413) and `service_unavailable` (503, `/health/ready`) are extra codes beyond the spec's table.
- Required value-type fields in request bodies (`isActive`, `price`, `durationMinutes`, working-interval `dayOfWeek`, business rule numbers) are nullable in the input DTOs and rejected when missing, so an omitted field can never silently become `false`/`0`.
- Startup initialization (migrations + Owner role) can be switched off with `Features__InitializeDatabase=false`; it exists for tests and tooling that must boot the app without a database.
- `docs/openapi.json` is exported by an integration test (not the build-time `Microsoft.Extensions.ApiDescription.Server` package, which would execute the app, including database initialization, during `dotnet build`).
- SignalR clients keep authenticating with the access token they connected with (long polling re-sends it on every poll), so when the 15-minute token expires the owner hub connection closes with 401; clients must obtain a fresh token and reconnect (and refetch state), exactly as the real-time rules already require after any reconnect.
- The owner hub aborts the connection when the signed-in owner has not created a business yet; the client reconnects after onboarding. The public hub aborts on a malformed slug and otherwise never checks existence.
- The job lock is a singleton `JobRunLock` (not a static field) so each host has its own gate; the run budget is configurable through `Jobs__BudgetSeconds` (default 25) so tests can exercise budget exhaustion.
- Within one job run the outbox is flushed in batches of 50 and keeps looping only while whole batches succeed, so a failing email provider is not retried repeatedly inside a single run; reminders are queued in batches of 100 and purges delete in batches of 500.
- Purge ages (30 days) are measured from `SentAtUtc` for outbox rows and from the later of `ExpiresAtUtc`/`RevokedAtUtc` for refresh tokens, so an owner token stays in the table for 7 + 30 days.
- Seeded demo appointments are created as `Manual` bookings without a customer email (the seeder bypasses min-notice for past dates and never emails invented customers, so enabling Brevo with seeding on is safe). Seeding is skipped as soon as the demo owner exists, and a concurrent second instance that loses the registration race simply skips.
- B10 results: 128 integration tests passed on 5 consecutive full runs (including the 20-parallel double-booking test) against SQL Server LocalDB. The Testcontainers code path (`mcr.microsoft.com/mssql/server:2022-latest`) is the default when `MAWID_TEST_SQLSERVER` is unset but could not be exercised here because Docker was unavailable; CI uses it.
- `docker-compose.yml` gives every variable a development-only default so `docker compose up --build` works without a `.env`; the api container runs with `ASPNETCORE_ENVIRONMENT=Production` (the same code path as the real host, with config from environment variables) and logs to stdout only. `appsettings.Development.json` is excluded from publish output and images so dev secrets never ship.
- Memory note for the Day-0 spike: the published API used about 150 MB working set on Windows after a handful of requests (workstation, non-concurrent GC). `Microsoft.Data.SqlClient` 7 pulls in Azure.Identity/MSAL; if the 256 MB host proves too tight, pin an older SqlClient or trim those assemblies.
- `deploy-backend.yml` deploys with Web Deploy only (the method MonsterASP documents for GitHub Actions; it replaces the earlier zip/ftp/webdeploy choice). It needs one secret, `WEBDEPLOY_PASSWORD`, and optionally the variable `WEB_ORIGIN` (the Vercel origin). Because the repository is public, nothing secret is put in the package: `scripts/write-production-settings.ps1` writes only public values, and all secrets live in the host panel's environment variables, which override it. The sync deletes files on the host that are not in the package, except `logs/`.
- The csproj sets `AspNetCoreHostingModel=InProcess` explicitly (production runs in-process under IIS); the published `web.config` was checked to contain it.
- Final verification (B15): a fresh `git clone` builds in Release with warnings-as-errors (0 warnings), all 331 tests pass, and `docs/openapi.json` is unchanged after the run. `smoke.ps1` and `smoke.sh` both pass against a locally running API (guest booking/cancel is limited to 10 per 10 minutes per IP, so wait between runs on the same server). `docker compose up --build`, the Testcontainers code path and the GitHub Actions workflows could not be checked on the development PC (no Docker); all three have since passed on GitHub (2026-12-26).
- Day-0 spike finding (local): the MSBuild property for workstation GC is `ServerGarbageCollection` (the spec's `ServerGarbageCollector` is not a real property), so the real API had been running with Server GC. Fixed in `Mawid.Api.csproj` (`System.GC.Server=false` now in the runtimeconfig); the spike uses the same setting. Locally the spike's working set is ~60 MB at startup and ~125 MB after 30 calls (Windows dev machine; the host's number is what check #8 needs).
- `docs/day0-results.md` ships as a template with every status `TODO`; TODO rows are not findings. Apply the real results (SignalR transport, how config is delivered, forwarded-header behaviour, DB compatibility level) in B6/B7/B13 once filled in.
- Day-0 finding (host, 2026-12-20): SignalR negotiates WebSockets on MonsterASP (SSE and Long Polling also work), so no transport restriction is needed in B7. `/diag` shows the real client IP as the connection address with no `X-Forwarded-*` headers, so rate limiting must keep working when those headers are absent (forwarded-headers handling must not be required for the client IP). Database login and Brevo are still unverified on the host; see `docs/day0-results.md`.
- Day-0 finding (host, 2026-12-20): the free host runs SQL Server 2025 **Express** (compatibility level 170) and applies EF migrations fine. Production settings and secrets go in the panel's environment variables (Website → Scripting → Environment variables, then Restart application), which override any settings file; use the **Local** connection string. Wrong database passwords repeated can get the IP blocked, so never loop retries against the host.
- Email provider (2026-12-23): Brevo holds new accounts in a manual review that asks for an own sending domain, a live website and a privacy policy, and SMTP2GO refuses Gmail sign-ups ("use an email at your own domain"). So a third provider, `Email:Provider=Gmail`, sends from the owner's own Gmail account through the Gmail API over HTTPS (`GmailEmailSender`, scope `gmail.send` only, OAuth refresh token kept in the host's environment variables, access token cached in memory). It needs no domain and no card, and Gmail signs the mail itself. Limits: about 500 messages a day on a free Gmail account, and the OAuth app must be published to "In production" (unverified is fine for one user) or Google expires the refresh token after 7 days. Brevo stays supported. The spike has a self-only `POST /email-test-gmail` for Day-0 check 4.
- The API serves two small HTML pages, `/` and `/privacy` (`SitePages`), because Google's OAuth consent screen for the Gmail sender links to them. They are excluded from OpenAPI and never touch the database.
- `X-Forwarded-*` headers are ignored unless `Features__TrustForwardedHeaders=true`. MonsterASP already gives the real client IP as the connection address and passes a client-sent `X-Forwarded-For` through unchanged (checked on the host on 2026-12-23), so honouring it, as the spec first said, would let anyone reset the per-IP rate limits.
- The deployed site seeds the demo salon, and its owner login (`demo@mawid.app`) is public on purpose, so anyone can edit that demo business.
- Host finding (2026-12-26): IIS answers `411` to a POST without `Content-Length`, even with no body, so `jobs.yml` calls the endpoint with `--data ''`.
- Password reset uses its own Identity token provider instead of the default one, which depends on Data Protection keys the host may lose on a restart. Nothing is stored, so no migration was needed. Rotating `Security__ManageTokenKey` also kills outstanding reset links. The answer is identical for unknown emails, but known ones take longer because the email is sent first; this is accepted because `register` already reveals existing accounts through `email_taken`.
- Dates outside 2000-01-01…2100-12-31 and page numbers above 100000 are `validation_failed` (the extremes overflowed and answered 500).
- Simultaneous identical requests: cancelling, completing or deleting time off twice succeeds; working hours are replaced in one transaction that locks the staff row (last save wins); staff-service changes that collide are `409 concurrency_conflict`.
- Phone numbers typed with Arabic-Indic or Persian digits are accepted and stored in the usual `+201…` form.
- The limit of 3 upcoming bookings per phone is checked before saving, so requests sent at exactly the same time can exceed it; the per-IP `booking-write` limit bounds that, and double booking stays impossible.
- Local load test (2026-12-26, Release build, SQL Server LocalDB, rate limits off, fake email): 150 simultaneous users and 200 open SignalR connections for 35 s, 22,903 requests, no 5xx, p95 about 0.5 s or less for reads and bookings, at most 214 MB private memory, no overlapping appointments. The GC heap limit of 160 MB is part of the build (`Mawid.Api.csproj`) because the GC may not see the 256 MB limit of the host. It shows correctness under pressure, not the capacity of the shared host.
- Frontend look: the site is a street of small shops during one working day. The product's own idea (free time slots) is the hero: a sun the visitor drags across the day, over real times of the demo salon, and the sky follows it. Awnings, shop signs and shutters carry the same idea into the booking page and the dashboard (the owner's shutter rises as the setup steps are finished). Everything is drawn with SVG and CSS, so there are no image files to license.
- Two font families that draw Arabic and Latin together: Alexandria for headings, IBM Plex Sans Arabic for text. Light by default for every visitor with a dark mode button (the choice is kept in `localStorage`; the system setting is not followed).
- GSAP moves only the landing page (the sun, the clouds, the schedule and the change of shop front); everything else is CSS. With "reduce motion" on, the sun jumps straight to its place and the clouds stay still.
- Arabic pages use Western digits (`ar-EG-u-nu-latn`) so times, prices and phone numbers read the same everywhere.
- The browser language is not detected: `/` always opens Arabic and the header switches language with a full page load, which keeps the query and the fragment (the manage link's token).
- Booking steps: date and time are one step, "Time" (calendar and times side by side, a bottom sheet for the times on phones), so the stepper shows five steps instead of the spec's six. The choices live in the address, so back, refresh and switching language keep them; personal details never do.
- A booking that fails because the server is unreachable is retried twice, then the visitor can confirm again; all of them send the same `Idempotency-Key` while the booking is unchanged.
- An unknown business page answers 200 with a "not found" page marked `noindex`, because Next.js has already started streaming the loading state; other unknown addresses answer 404.
- The business data behind a booking page is cached for 30 seconds on the Next.js server; days, times and bookings always come from the API directly.
- Owner session: the refresh token never reaches the page's scripts, and the access token does only for live updates (see `hub-token` below). Sign-in, sign-up, refresh and sign-out are route handlers under `/api/session/*` that keep the tokens in httpOnly, `SameSite=Lax` cookies (`Secure` in production), and `/api/v1/*` on the website passes an owner's calls to the same path on the API with the token added. Only the owner paths are allowed through, and changes must come from the site's own origin.
- Refresh tokens rotate and reuse signs the owner out everywhere, so all tabs of a browser share one refresh through the Web Locks API. A refresh that fails because the server is asleep keeps the session; only a refusal ends it.
- The API sees the web server's address for calls that go through the website, so its per-IP limits on sign-in (10 a minute) and refresh (30 a minute) are shared by all owners there. Accepted for the demo; the account lockout still protects each owner. Sending the visitor's address would need a trusted header, which the host does not support safely (see `X-Forwarded-*` above).
- The dashboard needs an account and a business. An owner without a business sees the "create" form at `/dashboard` instead of a separate wizard address; the setup steps (services, staff, hours) come after it on the dashboard's home page.
- The address hint while typing a slug asks the public business endpoint (404 means free), so no new API endpoint was added; the API's `slug_taken` stays the real check.
- The week starts on Saturday in the hours editor and the calendar, as in Egypt.
- Time off is entered as whole days.
- The shared link has no language in it (`/b/{slug}`) and opens Arabic, like the rest of the site. The poster with its QR code is drawn on a canvas in the browser and downloaded as a PNG; `uqr` makes the QR code. `sonner` shows the short "saved" messages.
- When an owner saves a change through the website, the cached business data is dropped at once, so the public page shows the change on the next visit. A change made directly on the API appears within 30 seconds.
- Next.js `cacheComponents` stays off; the pages are simple enough for static and per-request rendering.
- Frontend unit tests use Node's own test runner, so no test framework was added. Browser tests use Playwright with the Chrome already on the machine; they create their own shops, so they only ever run against a local or CI API.
- New endpoint `GET /owner/appointments/slots?serviceId&staffId?&date` for manual bookings: the public one applies the minimum notice, which an owner may ignore for a customer standing in the shop.
- SignalR cannot send cookies to another domain, so `POST /api/session/hub-token` on the website (same origin only, never cached) hands the page a 15-minute access token for the owner hub. The refresh token stays in its httpOnly cookie.
- Live updates are an extra in the dashboard too: lists are also refreshed when the window is focused or the connection returns.
- Dialogs and side panels give the focus back to whatever opened them through one shared hook, because Radix does so only for dialogs with their own trigger.
- The appointment calendar is hand-made (day by staff, week, and a plain list on phones), so no calendar library was added. The chosen day, view, filters and open appointment live in the address.
- Share pictures (Open Graph) are four static images, one per shop colour, instead of pictures made on request, which would need an Arabic font loaded on every call.
- The first text of a page has no entrance animation: hiding it until the script ran cost 19 points of Lighthouse performance on the booking page.
- The live website's address is in `frontend/.env.production` (it is public). Without it the site falls back to the production domain that Vercel provides. The first Vercel domain redirects to the current one.
