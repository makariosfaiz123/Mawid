# 07 — Testing Strategy

Tools: xUnit, Shouldly, NSubstitute, `FakeTimeProvider`, Testcontainers (SQL Server `mcr.microsoft.com/mssql/server:2022-latest`), `WebApplicationFactory<Program>`. Tests isolate themselves by creating fresh data (random slug/emails) — no global DB reset.

## Unit (`Mawid.UnitTests`)

### SlotCalculator (all pure, deterministic)
1. Single interval 10:00–14:00, 30-min service → starts 10:00 … 13:30 every 15 min (15 candidates).
2. Two intervals (10–14, 15–20) → no candidate crosses the break.
3. Service longer than the interval → no candidates from it.
4. Exact fit at interval end is allowed (13:30 + 30 = 14:00); 13:45 is not.
5. Occupied cells remove every overlapping start (booking 11:00–11:30 removes 10:45, 11:00, 11:15 for a 30-min service).
6. Occupied cell in the middle of a 90-min service window removes all starts whose range touches it.
7. Time-off date → empty.
8. Min-notice cutoff removes earlier starts; `null` bypasses.
9. Max-advance drops dates beyond today + N (using business-local "today"); `null` bypasses.
10. Business-local "today" uses the tz, not UTC (e.g., 23:30 UTC is already tomorrow in `Africa/Cairo`).
11. **DST spring-forward** (`America/New_York`, 2026-03-08, hours 01:00–04:00): real elapsed 2 h, no candidate inside the skipped hour, no exception.
12. **DST fall-back** (`America/New_York`, 2026-11-01, hours 00:30–03:00): real elapsed 3.5 h, no duplicate starts.
13. Half-hour zone (`Asia/Kolkata`): starts are on the UTC 15-min grid.
14. Results sorted ascending and distinct.

### Application
- Phone normalization table (valid/invalid cases from `03`).
- Validators: slug rules and reserved words, duration multiples of 15, working-hour overlaps, email format.
- Booking service with fakes: window rules, customer limit (3), "any staff" least-loaded assignment with deterministic tie-break, idempotency (same key same payload → replay, different payload → `idempotency_key_reuse`), state-machine transitions with `FakeTimeProvider`.
- Manage token: valid, tampered, wrong appointment id.
- Email templates: ar/en render, RTL attribute, dynamic values HTML-encoded, business-local time shown correctly.
- JWT/refresh logic: rotation, reuse detection revokes all.

### Architecture
Reflection test: Domain references only NodaTime (+ BCL); Application does not reference EF Core, ASP.NET Core, or Infrastructure; Infrastructure does not reference Api.

## Integration (`Mawid.IntegrationTests`, real SQL Server)
1. **Happy path:** register → create business → add service/staff/hours → availability shows slots → book → appointment and `D/15` slot rows exist → outbox has confirmation → `FakeEmailSender` received it.
2. **Double booking, same slot:** 20 parallel `POST` calls for the same staff/start → exactly **1** `201`, **19** `409 slot_taken`.
3. **Overlap, different start:** 30-min booking at 11:00, then a 30-min booking at 11:15 for the same staff → `409`.
4. **Any-staff under contention:** 2 staff, 3 parallel "any" bookings at the same start → 2 succeed on different staff, 1 gets `409`.
5. **Idempotency:** same `Idempotency-Key` twice → one appointment, second response `200` with `Idempotent-Replayed: true` and the same `manageToken`; parallel replay also yields one appointment.
6. **Cancel:** guest cancel frees the slots (rebooking works); after the cutoff → `422 cancellation_window_closed`; wrong token → `403 invalid_token`.
7. **Owner flows:** CRUD for services/staff/hours/time-off; time-off returns `conflictingAppointmentIds`; deactivation guard `has_upcoming_appointments`.
8. **Tenancy (IDOR):** owner B requesting owner A's service/staff/appointment ids → `404`.
9. **Auth:** register/login/refresh rotation; reusing an old refresh token revokes the family; lockout after 5 failures (`423`); expired access token → `401`.
10. **Rate limiting:** exceeding `booking-write` → `429` with `Retry-After` (test host configured with tiny limits).
11. **Jobs:** key required; reminders queued for eligible appointments only (24 h rule, created < 24 h before start is skipped); running twice queues once; failed email increments `Attempts` and is retried; cancelled appointment's reminder is skipped; overlapping run → `409 job_already_running`.
12. **SignalR:** a public-hub client receives `SlotsChanged` after a booking; an owner-hub client receives `AppointmentCreated`; owner hub without a token is rejected.
13. **Health:** `/health` returns 200 and performs no database call (verify by stopping the DB container or using a faulty connection string in a dedicated factory); `/health/ready` fails with the DB down.
14. **Errors:** every error response is `application/problem+json` with a `code`; validation errors list field paths.
15. **Seed:** running the initializer twice leaves exactly one demo business; demo business is bookable.

The concurrency test (2) must pass 5 times in a row; if it is flaky, fix the code, not the test.

## Coverage & CI
Collect coverage with `coverlet`; report it in CI output (no gate). CI runs unit + integration on `ubuntu-latest` (Docker available). Test results uploaded as artifacts.
