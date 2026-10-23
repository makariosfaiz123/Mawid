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
| 16 | Payments, email verification, password reset | Out of MVP |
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

## Assumptions made (Claude Code appends here)
_One line each: decision — why._
