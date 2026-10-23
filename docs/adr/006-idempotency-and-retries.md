# ADR-006: `Idempotency-Key` and the retry strategy for cold starts

**Status:** accepted

## Context
The free host can take ~30 seconds to wake up. Browsers, proxies and the frontend's own retry logic may therefore send
the same booking request twice, or retry after a timeout that actually succeeded. Without protection a customer ends up
with two appointments (or sees a confusing "slot taken" for their own booking).

## Decision
- The booking endpoints (guest and owner) accept an optional `Idempotency-Key` header (≤ 64 characters). The key is
  stored on the appointment behind a **unique filtered index** `(BusinessId, IdempotencyKey) WHERE IdempotencyKey IS NOT NULL`.
- The key is checked **before any time-based rule**, so a late retry still replays even after the notice window or the
  slot's availability has changed. A replay answers `200` with `Idempotent-Replayed: true` and the *original* booking
  (including the same `manageToken`); the same key with a different request is `422 idempotency_key_reuse`.
- Parallel retries are safe: when two requests with the same key race, the loser hits the unique index (or finds its
  twin's slot taken) and is answered as a replay rather than a conflict.
- Clients generate one key per booking attempt and reuse it on every retry; the frontend retries with backoff only for
  idempotent-safe calls.
- Other writes are naturally idempotent by design: cancelling twice as the same actor returns the current state, and
  marking an appointment completed twice is a no-op.

## Consequences
- Retried bookings never create a second appointment or a second confirmation email; the guest keeps one manage link.
- Keys live as long as the appointment row; there is no separate key table to purge.
- Booking is the only endpoint with replay semantics; other `POST`s rely on idempotent transitions instead.
