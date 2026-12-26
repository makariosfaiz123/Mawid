# 06 — Real-time, Email Outbox & Jobs

Principle: **the API is the source of truth; real-time and jobs are enhancements.** Any client must work correctly with only REST. Nothing may depend on a long-running timer inside the API process, because the free host idles.

## SignalR
Port `IRealtimeNotifier` (Application), implemented in Api with `IHubContext<…>`. Calls are best effort: catch and log, never fail a request because a push failed.

### `PublicHub` — `/hubs/public?slug={slug}`
- Anonymous. `OnConnectedAsync` validates the slug **format only** (no DB hit) and joins group `biz:{slug}`.
- Server → client event `SlotsChanged` with `{ "date": "2026-11-02", "staffId": "…" }` (business-local date). Raised on booking created, cancelled, and time-off changes. Clients refetch slots for the date they are viewing.

### `OwnerHub` — `/hubs/owner`
- `[Authorize(Roles = "Owner")]`; on connect resolves the owner's business and joins group `owner:{businessId}`.
- Events: `AppointmentCreated`, `AppointmentUpdated`, `AppointmentCancelled` with `{ "id", "startUtc", "staffId", "status" }`. Clients refetch the list/detail.

### Transport & resilience
Allow WebSockets, ServerSentEvents, LongPolling (default negotiation); apply Day-0 findings (if WebSockets are blocked on the host, SSE/LongPolling still work). `KeepAliveInterval` 15 s. Clients use automatic reconnect and **refetch state after every reconnect** (the server may have slept).

## Email outbox
### Why
Sending email inside the request can fail or time out on a small host, and fire-and-forget work can be killed when the process recycles. The outbox row is written **in the same transaction** as the booking, so an email is never lost; dispatch is retried by the jobs endpoint.

### Flow
1. Application services add `EmailOutboxMessage` rows (rendered subject + HTML) in the same `SaveChanges` as the business change.
2. After commit, `OutboxDispatcher.TryDispatchAsync(ids)` sends immediately with a 5 s overall budget (best effort).
3. Anything unsent (`SentAtUtc IS NULL`, `Attempts < 5`) is retried by `/internal/jobs/run`, oldest first.
4. On success set `SentAtUtc`; on failure `Attempts++`, `LastError` (≤ 500 chars, no secrets).
5. For `Reminder` kind, before sending verify the appointment is still `Confirmed`; otherwise mark it sent (skipped).

### `IEmailSender`
`SendAsync(to, toName, subject, htmlBody, ct)`. 
- `BrevoEmailSender`: `POST https://api.brevo.com/v3/smtp/email`, header `api-key`, JSON `{ sender:{name,email}, to:[{email,name}], subject, htmlContent }`. Verify the current request shape and free-plan limits in Brevo's documentation during implementation. Timeout 10 s, one retry on transient errors via the resilience handler.
- `FakeEmailSender`: stores messages in memory (used by tests) and logs a masked line in dev.

### Templates (`IEmailTemplateRenderer`, code-based, no Razor)
Four kinds × two languages (`ar` with `dir="rtl"`, `en`). Content: business name, service, staff, **business-local** date and time (formatted with `ar-EG` / `en-GB` cultures), duration, price, business phone/address, manage link, cancellation cutoff note (`CancellationCutoffMinutes` rendered as hours). Link format: `{App__PublicWebBaseUrl}/{lang}/b/{slug}/manage/{appointmentId}#token={manageToken}`.
- `BookingConfirmation` — "Your appointment is confirmed" + manage link.
- `CancellationByCustomer` — "You cancelled your appointment" (receipt).
- `CancellationByOwner` — "Your appointment was cancelled by {business}" + reason if given + link to rebook `/b/{slug}`.
- `Reminder` — "Reminder: your appointment tomorrow" + manage link.
`PasswordReset` (ar/en) is an account email without appointment data: greeting, reset link, lifetime note. An unsent one is dropped once its link has expired.
Inline CSS only, single-column, 600 px max, readable without images. Encode all dynamic values.

## Jobs — `POST /internal/jobs/run`
Auth: `X-Job-Key`. Guarded by an in-process lock (`SemaphoreSlim(1)`): if a run is active return `409 job_already_running`. Total budget **25 s**; every stage is bounded and stops early when the budget is spent. Safe to call any number of times.

Stages:
1. **Queue reminders** (rules in `03`), batch ≤ 100. Per appointment: set `ReminderQueuedAtUtc`, insert outbox row, `SaveChanges` per batch; a `DbUpdateConcurrencyException` means another run took it → skip.
2. **Flush outbox**, batch ≤ 50, per message timeout 10 s.
3. **Purge:** refresh tokens expired/revoked > 30 days ago; outbox rows sent > 30 days ago. Batch deletes ≤ 500 each (`ExecuteDeleteAsync`).

Response:
```json
{ "remindersQueued": 3, "emailsSent": 5, "emailsFailed": 0,
  "refreshTokensPurged": 2, "outboxPurged": 10, "durationMs": 840, "budgetExhausted": false }
```

### Who calls it
GitHub Actions `jobs.yml` hourly (`workflow_dispatch` too). `keepalive.yml` pings `/health` every 10 minutes (no DB). Notes for the README: GitHub cron can be delayed by several minutes; scheduled workflows in a public repo are disabled after 60 days without repository activity (re-enable or push a commit); optional second pinger (UptimeRobot) as backup.

### Lazy correctness (why nothing else needs a worker)
- Availability always derives from `AppointmentSlots`, so there are no expiring holds in the MVP (payments are out of scope).
- Phase 2 (deposits): add a `Pending` status with `HoldExpiresAt`; treat expired holds as free in the calculator and delete them inside the booking transaction before inserting — correctness stays independent of any job.
