# 04 — REST API (v1)

Base path `/api/v1`. JSON camelCase. Instants are ISO-8601 UTC with `Z`. Local dates are `yyyy-MM-dd`, local times `HH:mm`. IDs are GUIDs. Errors are `application/problem+json`.

## Error format
```json
{
  "type": "https://httpstatuses.com/409",
  "title": "The selected time is no longer available.",
  "status": 409,
  "detail": "Another booking took this slot. Please choose another time.",
  "code": "slot_taken",
  "traceId": "00-...",
  "errors": { "customer.phone": ["Enter a valid Egyptian mobile number."] }
}
```
`errors` appears only for `validation_failed`.

## Error codes
| Code | HTTP | Meaning |
|---|---|---|
| `validation_failed` | 400 | Invalid input |
| `unauthorized` | 401 | Missing/invalid JWT |
| `invalid_credentials` | 401 | Wrong email/password |
| `refresh_token_invalid` | 401 | Unknown/expired/revoked refresh token |
| `reset_token_invalid` | 422 | Unknown, expired or already used password reset link |
| `forbidden` | 403 | Authenticated but not allowed |
| `invalid_token` | 403 | Wrong guest manage token |
| `not_found` | 404 | Missing, or belongs to another business |
| `slot_taken` | 409 | Time no longer free / not a valid candidate |
| `concurrency_conflict` | 409 | RowVersion mismatch |
| `slug_taken`, `email_taken`, `business_already_exists` | 409 | Uniqueness |
| `job_already_running` | 409 | Overlapping job run |
| `business_inactive`, `outside_booking_window`, `staff_not_offering_service`, `too_many_upcoming_bookings`, `cancellation_window_closed`, `invalid_status_transition`, `has_upcoming_appointments`, `idempotency_key_reuse` | 422 | Business-rule violations |
| `account_locked` | 423 | Identity lockout (5 failures → 5 min) |
| `rate_limited` | 429 | Includes `Retry-After` |

## Rate-limit policies (per client IP, fixed window, configurable)
`public-read` 120/min · `booking-write` 10 per 10 min (create/cancel by guests) · `auth` 10/min (login, register, forgot/reset password) and 30/min (refresh). `/health` and `/internal/**` are not limited.

## Public (anonymous)
| Method & path | Notes |
|---|---|
| `GET /public/businesses/{slug}` | Business info, booking rules, active services, active staff with `serviceIds` |
| `GET /public/businesses/{slug}/availability/days?serviceId&staffId?&from&to` | `{ "days": [{ "date": "2026-11-02", "slotCount": 14 }] }`, range ≤ 62 days, only days with slots |
| `GET /public/businesses/{slug}/availability/slots?serviceId&staffId?&date` | `{ "date", "timeZoneId", "slots": [{ "startUtc", "localTime": "10:00" }] }` |
| `POST /public/businesses/{slug}/appointments` | Header `Idempotency-Key` (optional, ≤ 64 chars). `201` new, `200` replay |
| `GET /public/appointments/{id}` | Header `X-Manage-Token`. Details + `canCancel`, `cancelUntilUtc`, business contact |
| `POST /public/appointments/{id}/cancel` | Header `X-Manage-Token`. Body `{}`. Idempotent |

Business response:
```json
{ "slug": "demo-salon", "name": "صالون النخبة", "description": null, "phone": "+20…", "address": "…",
  "timeZoneId": "Africa/Cairo", "isAcceptingBookings": true,
  "bookingRules": { "minNoticeMinutes": 120, "maxAdvanceDays": 60, "cancellationCutoffMinutes": 240 },
  "services": [{ "id": "…", "name": "قص شعر", "description": null, "durationMinutes": 30, "price": 150.00 }],
  "staff": [{ "id": "…", "name": "أحمد", "serviceIds": ["…"] }] }
```
Create booking request / `201` response:
```json
{ "serviceId": "…", "staffId": null, "startUtc": "2026-11-02T08:00:00Z",
  "customer": { "name": "…", "phone": "01012345678", "email": "a@b.com" },
  "language": "ar", "notes": null }
```
```json
{ "id": "…", "status": "Confirmed", "startUtc": "…", "endUtc": "…",
  "service": { "id": "…", "name": "…", "durationMinutes": 30, "price": 150.00 },
  "staff": { "id": "…", "name": "…" },
  "customer": { "name": "…", "phone": "+201012345678", "email": "a@b.com" },
  "manageToken": "…", "cancelUntilUtc": "…" }
```

## Auth
| Method & path | Notes |
|---|---|
| `POST /auth/register` | `{ email, password, fullName }` → `201` tokens + user. Creates `Owner` |
| `POST /auth/login` | `{ email, password }` → tokens |
| `POST /auth/refresh` | `{ refreshToken }` → new pair (rotation) |
| `POST /auth/logout` | `{ refreshToken }` → revoke, `204` |
| `POST /auth/forgot-password` | `{ email, language? }` → always `204`; emails a reset link when the account exists |
| `POST /auth/reset-password` | `{ token, newPassword }` → `204`; `reset_token_invalid` (422) when the link is unknown, expired or used |
| `GET /auth/me` | `[Authorize]` → user + `hasBusiness` + business summary |

Token response: `{ "accessToken", "accessTokenExpiresAtUtc", "refreshToken", "refreshTokenExpiresAtUtc", "user": { "id", "email", "fullName" } }`. Password rule: ≥ 8 chars with at least one digit.

## Owner (`[Authorize(Roles = "Owner")]`, all scoped to the owner's business)
| Method & path | Notes |
|---|---|
| `POST /owner/business` | create (`name, slug, phone?, address?, description?, timeZoneId?`) → `409 business_already_exists / slug_taken` |
| `GET /owner/business`, `PUT /owner/business` | update name, description, phone, address, minNotice, maxAdvance, cutoff, isActive (slug and time zone are immutable) |
| `GET /owner/services`, `POST /owner/services`, `PUT /owner/services/{id}`, `DELETE /owner/services/{id}` | DELETE = archive (`IsActive=false`); `has_upcoming_appointments` guard; PUT can reactivate |
| `GET /owner/staff`, `POST /owner/staff`, `PUT /owner/staff/{id}`, `DELETE /owner/staff/{id}` | same archive semantics |
| `PUT /owner/staff/{id}/services` | `{ "serviceIds": [...] }` replace set |
| `GET /owner/staff/{id}/working-hours`, `PUT …/working-hours` | `{ "intervals": [{ "dayOfWeek": 6, "start": "10:00", "end": "14:00" }] }` replace all |
| `GET /owner/staff/{id}/time-off`, `POST …/time-off`, `DELETE /owner/time-off/{id}` | POST body `{ startDate, endDate, reason? }` → `201` with `conflictingAppointmentIds` |
| `GET /owner/appointments?from&to&staffId?&status?&page&pageSize` | local dates, range ≤ 92 days, `pageSize ≤ 100`, sorted by `StartUtc` → `{ items, page, pageSize, totalCount }` |
| `GET /owner/appointments/slots?serviceId&staffId?&date` | free times for a manual booking; same shape as the public slots, without the minimum notice |
| `GET /owner/appointments/{id}` | full details |
| `POST /owner/appointments` | manual booking (same body as public + `staffId` optional, email optional) |
| `POST /owner/appointments/{id}/cancel` | `{ "reason": "…" }` optional |
| `POST /owner/appointments/{id}/complete`, `…/no-show` | |
| `GET /owner/dashboard/summary?from&to` | default current month, range ≤ 92 days |

Appointment list item: `{ id, status, startUtc, endUtc, localDate, localStartTime, service:{id,name,durationMinutes}, staff:{id,name}, customer:{name,phone,email}, price, source, notes, rowVersion }`. Mutating owner endpoints accept `rowVersion` (base64) in the body where a concurrent edit matters; mismatch → `concurrency_conflict`.

Dashboard summary:
```json
{ "from": "2026-11-01", "to": "2026-11-30",
  "totals": { "confirmed": 12, "completed": 40, "cancelled": 5, "noShow": 2 },
  "revenueCompleted": 7200.00, "upcomingToday": 4, "next7Days": 19,
  "byService": [{ "serviceId": "…", "name": "…", "count": 20 }],
  "byStaff": [{ "staffId": "…", "name": "…", "count": 25 }] }
```

## Internal & ops
| Method & path | Notes |
|---|---|
| `GET /health` | `200 { "status": "ok", "version", "timeUtc" }` — **no DB access** |
| `GET /health/ready` | checks DB connectivity; not for pinging |
| `POST /internal/jobs/run` | header `X-Job-Key`; see `06-realtime-email-jobs.md` |
| `GET /openapi/v1.json`, Scalar at `/docs` | when `Features__ExposeApiDocs=true` |

## Hubs
`/hubs/public?slug={slug}` (anonymous) and `/hubs/owner` (JWT via `access_token` query). See `06-realtime-email-jobs.md`.

## Validation rules (FluentValidation)
- Names 2–100 chars; description ≤ 500; notes ≤ 500; reason ≤ 300.
- Email: valid format, ≤ 254. Phone: Egyptian mobile (see `03`).
- `durationMinutes` multiple of 15 in 15–480; `price` 0–100000.
- Working hours: start < end, multiples of 15, no overlaps per day, ≤ 4 intervals per day.
- Slug rules in `02`. `language` ∈ {`ar`,`en`} (default `ar`). Date ranges validated per endpoint.
