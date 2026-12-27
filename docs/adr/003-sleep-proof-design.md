# ADR-003: Sleep-proof design — outbox, externally triggered idempotent jobs, `/health` without the database

**Status:** accepted

## Context
Production runs on a free plan (256 MB RAM, one database, a host that idles and may recycle the process at any time,
no card, no background workers we can rely on). A design that depends on a timer inside the API process, or on
fire-and-forget work, would lose emails and reminders.

## Decision
- **No always-on worker.** Hangfire and hosted background services are rejected.
- **Email outbox.** The email row is written in the same transaction as the business change, so it cannot be lost.
  After commit the API tries to send immediately with a 5-second budget (best effort); anything unsent
  (`SentAtUtc IS NULL`, fewer than 5 attempts) is retried by the jobs endpoint, oldest first.
- **Idempotent jobs endpoint.** `POST /internal/jobs/run` (shared-secret header, constant-time compare) queues 24-hour
  reminders, flushes the outbox and purges old rows. It is guarded by an in-process lock (a second concurrent run gets
  `409 job_already_running`), bounded to a 25-second budget with every stage capped, and safe to call any number of
  times: reminders use `ReminderQueuedAtUtc` plus the `RowVersion` check so overlapping runs cannot double-queue.
  GitHub Actions calls it hourly.
- **Lazy correctness.** Availability always derives from `AppointmentSlots`; there are no expiring holds that a job
  must clean up.
- **`/health` never touches the database**, so a keep-alive ping every 10 minutes keeps the process warm without
  waking (and billing) the database. `/health/ready` is the connectivity check and is not meant for pinging.
- Real time (SignalR) is an enhancement: every client must work with REST alone and refetch after reconnecting.

## Consequences
- Emails are at-least-once; in a rare race an immediate dispatch and a job run could both send one message.
- Reminder timing has the granularity of the cron (hourly on paper; GitHub was measured to run it every 3 to 8 hours) — acceptable for a 24-hour reminder.
- GitHub disables scheduled workflows in public repositories after 60 days without activity; documented in the README,
  with a second pinger (e.g. UptimeRobot) as optional backup.
- The first request after idling can take ~30 s; the frontend shows a "waking up" banner and all booking writes are idempotent (ADR-006).
