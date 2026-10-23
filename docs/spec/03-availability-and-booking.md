# 03 — Availability & Booking Logic

This is the heart of the project. `SlotCalculator` is a **pure function in Domain** (no I/O, no clock) so it can be tested exhaustively.

## SlotCalculator

### Input (per staff, per business-local date)
- `DateTimeZone tz` (NodaTime), `LocalDate date`, `Instant now`
- `int durationMinutes` (multiple of 15)
- `IReadOnlyList<(LocalTime Start, LocalTime End)> intervals` — the staff's working intervals for `date.DayOfWeek`
- `bool isTimeOff` — date falls inside a time-off range
- `ISet<Instant> occupiedSlotStarts` — 15-min cell starts already taken for this staff
- `int? minNoticeMinutes`, `int? maxAdvanceDays` — `null` = bypass (owner manual booking)

### Algorithm
1. If `isTimeOff` or no intervals → empty.
2. For each interval: `S = tz.AtLeniently(date + Start).ToInstant()`, `E = tz.AtLeniently(date + End).ToInstant()`. Skip if `E <= S`. (`AtLeniently`: a skipped local time moves forward by the gap; an ambiguous time takes the later occurrence. Intervals are measured in **real elapsed time**.)
3. For `t = S; t + D ≤ E; t += 15 min`: the candidate is valid if every cell `t + k·15min` (`k = 0 … D/15 − 1`) is **not** in `occupiedSlotStarts`.
4. If `minNoticeMinutes` is set, drop candidates with `t < now + minNotice`.
5. If `maxAdvanceDays` is set, drop the whole date when `date > today(tz, now) + maxAdvanceDays`.
6. Return candidates sorted ascending and distinct by start.

Grid alignment holds because every supported zone offset is a multiple of 15 minutes and working-hour times are multiples of 15.

### Aggregators (Application `AvailabilityService`)
- **Slots for a date:** eligible staff = active staff who offer the active service (if `staffId` is given: just that one, and it must offer the service, else `staff_not_offering_service`). Load in three queries for the whole range: working hours, time-offs, occupied slot starts. Run the calculator per staff. Merge by start; for "any" a start is valid if at least one staff member is free.
- **Days for a range** (`from..to`, max 62 days): same, returning only dates with ≥ 1 slot and `slotCount`.
- Response times include `startUtc` and business-local `localTime` (`HH:mm`).

## Booking use case (`BookingService.CreateAsync`)
Inputs: business slug (or owner's business), `serviceId`, optional `staffId`, `startUtc`, customer, language, notes, source (`Online`/`Manual`), optional `Idempotency-Key`.

Order of checks (first failure wins):
1. Validation → `validation_failed` (400). Phone normalized (below). `startUtc` must be on the 15-minute grid.
2. Business exists (`not_found`).
3. **Idempotency (before any time-based rule, so a late retry still replays):** if the key exists for this business → same service/staff/start/phone → return the original appointment (HTTP 200, header `Idempotent-Replayed: true`); different payload → `idempotency_key_reuse` (422).
4. Business `IsActive` (`business_inactive`, 422).
5. Service exists, active, belongs to business (`not_found`).
6. If `staffId`: staff exists, active, in business (`not_found`) and offers the service (`staff_not_offering_service`, 422).
7. **Online only:** `startUtc ≥ now + MinNotice` and date ≤ today + MaxAdvance → else `outside_booking_window` (422).
8. **Online only:** count `Confirmed` appointments with `StartUtc > now` for the same normalized phone in this business; if ≥ 3 → `too_many_upcoming_bookings` (422).
9. Resolve staff: if specific, use it. If "any": eligible staff for which the calculator contains `startUtc`; order by (number of non-cancelled appointments that business-local day ascending, `SortOrder`, `Name`).
10. For the chosen staff re-run the calculator for that date (without the notice/advance filters for Manual) and confirm `startUtc` is a valid candidate; otherwise `slot_taken` (409).
11. Build `Appointment` (Confirmed, snapshots, `CreatedAtUtc`), `D/15` `AppointmentSlot` rows, and an `EmailOutbox` row (`BookingConfirmation`, if an email exists). **One `SaveChangesAsync`.**
12. If the save throws a unique violation: slot PK → for "any" try the next eligible staff, else `slot_taken` (409); `UX_Appointments_Business_IdempotencyKey` → load and return the existing appointment (replay).
13. After commit (best effort, never fails the request): `IRealtimeNotifier.SlotsChanged` + `AppointmentCreated`, then `OutboxDispatcher.TryDispatchAsync` for the new outbox ids with a 5 s budget.

### Phone normalization (`PhoneNumber` value object)
Strip spaces, `-`, `(`, `)`. Accept prefixes `+20`, `0020`, `20`, or a leading `0`. After removing the prefix the remainder must be `1[0125]` + 8 digits. Canonical form `+201XXXXXXXXX`. Examples: `01012345678` → `+201012345678`; `+20 101 234 5678` → `+201012345678`; `0020 112 345 6789` → `+201123456789`. Invalid (reject): `0212345678` (landline), `010123456` (too short), `01312345678` (prefix `13` not allowed), `+9665…` (not Egyptian).

### Manage token
`token = Base64Url(HMACSHA256(Security__ManageTokenKey, appointmentId.ToByteArray()))`. Returned in the booking response and in the email link (as URL fragment). Verification recomputes and compares with `FixedTimeEquals`. Wrong token → `invalid_token` (403).

## State machine
| From | To | Actor | Condition | Side effects |
|---|---|---|---|---|
| Confirmed | CancelledByCustomer | customer (token) | `now ≤ StartUtc − CancellationCutoff` else `cancellation_window_closed` | delete slots, outbox `CancellationByCustomer`, realtime |
| Confirmed | CancelledByOwner | owner | `now < StartUtc` | delete slots, outbox `CancellationByOwner` (reason optional), realtime |
| Confirmed | Completed | owner | `now ≥ StartUtc` | — |
| Confirmed | NoShow | owner | `now ≥ StartUtc` | — |
Anything else → `invalid_status_transition` (422). Cancelling an already-cancelled appointment as the same actor is idempotent (200 with current state). Appointment updates use `RowVersion`; a conflict → `concurrency_conflict` (409).

## Owner rules
- **Manual booking** uses the same service with `source=Manual`: bypass min-notice/max-advance and the 3-booking limit; still respects working hours, time off, and conflicts; email optional.
- **Time-off creation** returns `201` plus `conflictingAppointmentIds` (upcoming `Confirmed` appointments inside the range). It never cancels anything automatically.
- **Deactivating** a service or staff member that still has upcoming `Confirmed` appointments → `has_upcoming_appointments` (422).
- Changing working hours never touches existing appointments.

## Reminders (decided here, executed by jobs — see 06)
Eligible: `Confirmed`, `ReminderQueuedAtUtc IS NULL`, `now < StartUtc ≤ now + 24h`, `StartUtc − CreatedAtUtc > 24h`, email present. Queueing sets `ReminderQueuedAtUtc` and inserts the outbox row in one `SaveChanges`; the `RowVersion` check makes overlapping job runs safe.

## Invariants (must hold, test them)
1. No two non-cancelled appointments overlap for the same staff.
2. `AppointmentSlots` row count for an appointment = `DurationMinutes / 15` while it is `Confirmed`; 0 after cancellation.
3. Every stored instant is UTC; every displayed time is business-local.
4. A booking never succeeds partially (appointment + slots + outbox together or nothing).
5. Replaying the same `Idempotency-Key` never creates a second appointment.
