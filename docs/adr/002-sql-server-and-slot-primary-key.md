# ADR-002: SQL Server and the `AppointmentSlots` primary key prevent double booking

**Status:** accepted

## Context
Two customers must never hold the same staff time, even when their requests arrive in the same millisecond, on a host
where several requests and (later) several instances may run. Application-level checks ("is the slot free?") are
inherently racy; locks in memory do not survive restarts or scale-out.

## Decision
The database arbitrates. A booking of duration *D* inserts *D/15* rows into `AppointmentSlots`, whose primary key is
`(StaffId, SlotStartUtc)`, in the **same `SaveChanges`** (one transaction) as the appointment and its email outbox row.
Any overlap touches at least one common 15-minute cell and violates the key, so the second writer fails with a unique
violation that the unit of work translates into `slot_taken` (409). Cancelling deletes the rows. Slot starts are always
inserted in ascending order so concurrent overlapping bookings queue on a key instead of deadlocking.

The availability calculator (a pure function) decides what to *offer*; the primary key decides what is *allowed*. For
"any available staff" a collision simply moves on to the next eligible staff member. SQL Server is the primary database
(what the target job market uses); the design relies only on a composite primary key, so it ports to PostgreSQL.

## Consequences
- Correctness holds under concurrency without distributed locks: the 20-parallel-request test yields exactly one `201`
  and nineteen `409`s, repeatedly.
- A booking never succeeds partially: appointment, slots and outbox are all-or-nothing.
- Storage grows with duration (a 90-minute booking writes six rows); trivial at this scale.
- Grid alignment matters: every supported time-zone offset is a multiple of 15 minutes and working hours are validated
  to be multiples of 15, so cells always line up on the UTC grid.
