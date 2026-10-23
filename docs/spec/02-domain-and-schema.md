# 02 — Domain & Database Schema

Conventions: all `*Utc` columns are `datetime2(0)` (UTC, whole seconds); strings are `nvarchar`; PKs are `uniqueidentifier` created in code with `Guid.CreateVersion7()`; enums stored as `tinyint`; money `decimal(10,2)`. Table names are plural PascalCase. Child FKs are `Restrict` unless stated (we archive with `IsActive`, we do not hard-delete).

## Enums
- `AppointmentStatus`: `Confirmed=0, CancelledByCustomer=1, CancelledByOwner=2, Completed=3, NoShow=4`
- `AppointmentSource`: `Online=0, Manual=1`
- `EmailKind`: `BookingConfirmation=0, CancellationByCustomer=1, CancellationByOwner=2, Reminder=3`

## Tables

### AspNetUsers (Identity, extended)
`ApplicationUser : IdentityUser<Guid>` + `FullName nvarchar(100)`, `CreatedAtUtc`. Role `Owner` (seeded). Lives in Infrastructure; Domain only knows `OwnerUserId : Guid`.

### Businesses
| Column | Type | Notes |
|---|---|---|
| Id | uniqueidentifier PK | |
| OwnerUserId | uniqueidentifier | **unique** (one business per owner), FK → AspNetUsers |
| Name | nvarchar(100) | required |
| Slug | nvarchar(40) | **unique**, `^[a-z0-9]+(?:-[a-z0-9]+)*$`, 3–40 chars, reserved words rejected (`api, admin, b, auth, www, app, login, register, dashboard, health, hubs, internal, static`) |
| Description | nvarchar(500) | null |
| Phone | nvarchar(20) | null |
| Address | nvarchar(200) | null |
| TimeZoneId | nvarchar(64) | IANA id validated against NodaTime TZDB; **immutable**; default `Africa/Cairo` |
| MinNoticeMinutes | int | default 120, range 0–10080 |
| MaxAdvanceDays | int | default 60, range 1–90 |
| CancellationCutoffMinutes | int | default 240, range 0–10080 |
| IsActive | bit | default 1 (false = page visible but booking returns `business_inactive`) |
| CreatedAtUtc | datetime2(0) | |

### Services
Id, BusinessId (FK), Name nvarchar(100), Description nvarchar(300) null, **DurationMinutes int** (CHECK `% 15 = 0` AND 15–480), **Price decimal(10,2)** (CHECK ≥ 0), IsActive, SortOrder int, CreatedAtUtc. Index `(BusinessId, IsActive, SortOrder)`.

### Staff
Id, BusinessId (FK), Name nvarchar(100), Phone nvarchar(20) null, IsActive, SortOrder, CreatedAtUtc. Index `(BusinessId, IsActive, SortOrder)`.

### StaffServices
PK `(StaffId, ServiceId)`. FKs to Staff and Services, both `Cascade`.

### WorkingHours
Id, StaffId (FK, Cascade), **DayOfWeek tinyint** (0 = Sunday … 6 = Saturday, same as `System.DayOfWeek`), **StartTime time(0)**, **EndTime time(0)** (CHECK Start < End). Index `(StaffId, DayOfWeek)`. Application validation: both times multiples of 15 min, no overlap within the same staff+day, max 4 intervals per day. A day with no rows = day off.

### TimeOffs
Id, StaffId (FK, Cascade), **StartDate date**, **EndDate date** (inclusive, CHECK Start ≤ End), Reason nvarchar(200) null. Business-local whole days. Index `(StaffId, StartDate, EndDate)`.

### Appointments
| Column | Type | Notes |
|---|---|---|
| Id | uniqueidentifier PK | |
| BusinessId, StaffId, ServiceId | FK | Restrict |
| StartUtc, EndUtc | datetime2(0) | CHECK End > Start; aligned to 15 min |
| Status | tinyint | |
| ServiceName, DurationMinutes, Price | snapshot | copied at booking time |
| CustomerName | nvarchar(100) | |
| CustomerPhone | nvarchar(20) | normalized `+201XXXXXXXXX` |
| CustomerEmail | nvarchar(254) | null only for Manual |
| CustomerLanguage | nvarchar(2) | `ar` / `en` |
| Notes | nvarchar(500) | null |
| Source | tinyint | |
| IdempotencyKey | nvarchar(64) | null |
| CancelledAtUtc | datetime2(0) | null |
| CancellationReason | nvarchar(300) | null |
| ReminderQueuedAtUtc | datetime2(0) | null |
| CreatedAtUtc | datetime2(0) | |
| RowVersion | rowversion | optimistic concurrency |

Indexes: `(BusinessId, StartUtc)`, `(StaffId, StartUtc)`, `(BusinessId, CustomerPhone, Status, StartUtc)`, `(Status, StartUtc)`, and **unique filtered** `UX_Appointments_Business_IdempotencyKey` on `(BusinessId, IdempotencyKey)` WHERE `IdempotencyKey IS NOT NULL`.

### AppointmentSlots — the double-booking guard
| Column | Type | Notes |
|---|---|---|
| StaffId | uniqueidentifier | FK → Staff (Restrict) |
| SlotStartUtc | datetime2(0) | start of a 15-minute cell |
| AppointmentId | uniqueidentifier | FK → Appointments, **Cascade**, index |

**PK `(StaffId, SlotStartUtc)`.** A booking of duration D inserts D/15 rows in the same `SaveChanges` as the appointment. A second booking touching any of those cells violates the PK → rejected by the database even under perfect concurrency. Cancelling deletes the rows (frees the time). Completed/NoShow rows may stay.

### EmailOutbox
Id, AppointmentId (nullable, no FK), Kind tinyint, ToEmail nvarchar(254), ToName nvarchar(100), Subject nvarchar(200), HtmlBody nvarchar(max), CreatedAtUtc, SentAtUtc null, Attempts int default 0, LastError nvarchar(500) null. Index `(SentAtUtc, Attempts, CreatedAtUtc)`.

### RefreshTokens
Id, UserId (FK), TokenHash nvarchar(64) **unique** (hex SHA-256 of the raw token), CreatedAtUtc, ExpiresAtUtc, RevokedAtUtc null, ReplacedByTokenId uniqueidentifier null. Index `UserId`.

## Relationships (summary)
Owner(1) — Business(1) — Services(n), Staff(n); Staff(n) — Services(n) via StaffServices; Staff(1) — WorkingHours(n), TimeOffs(n); Business(1) — Appointments(n); Appointment(1) — AppointmentSlots(n).

## EF Core notes
- One `IEntityTypeConfiguration<T>` per entity, in Infrastructure; Domain stays clean of EF attributes.
- Value converters ensure `DateTime.Kind = Utc` on read. `TimeOnly`/`DateOnly` map natively (`time(0)`, `date`).
- `UseSqlServer(..., o => o.EnableRetryOnFailure(...))`. If the target SQL Server is older than EF's default compatibility level, pin it with `UseCompatibilityLevel(...)` (Day-0 verifies against the real host).
- One `SaveChangesAsync` = one transaction: appointment + slots + outbox rows are written together. Do not open manual transactions around it.
- Initial migration named `InitialCreate`; migrations folder lives in Infrastructure. `Features__RunMigrationsOnStartup` applies them at boot.

## Seed (`DemoDataSeeder`, idempotent)
- Owner `Seed__DemoOwnerEmail` / `Seed__DemoOwnerPassword`, role Owner.
- Business **صالون النخبة**, slug `demo-salon`, `Africa/Cairo`, phone and address filled, defaults 120 / 60 / 240.
- Services: قص شعر (30 min, 150), حلاقة دقن (15 min, 80), قص + دقن (45 min, 200), صبغة (90 min, 400).
- Staff: أحمد, محمود, يوسف. All offer the first three services; أحمد and يوسف also offer صبغة.
- Hours (all staff): Saturday–Thursday `10:00–14:00` and `15:00–20:00`; Friday off. One staff member has a 3-day time-off range starting next week.
- 6–10 future appointments (relative to "now", spread over the next 5 days, mixed statuses) created through the real booking service so the slot table is populated consistently, plus 3 past `Completed` and 1 `NoShow`.
- Never seeds when the demo owner already exists.
