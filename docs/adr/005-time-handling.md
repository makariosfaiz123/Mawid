# ADR-005: Time — UTC storage, NodaTime time zones, business-local display, DST handling

**Status:** accepted

## Context
Customers book "10:00 tomorrow" in the business's wall-clock time. Egypt observes daylight saving time again, and the
product should work for any IANA zone. Bugs here are silent: an appointment an hour off, a missing slot on a DST day, a
"today" that is wrong near midnight UTC.

## Decision
- **Store UTC.** Every `*Utc` column is `datetime2(0)` and is read back with `Kind = Utc`. `DateTime.Now/UtcNow` is
  banned; services receive a `TimeProvider`, which tests replace with a fake clock.
- **Business-local conversion happens inside the Domain with NodaTime** (`BusinessTime`, `SlotCalculator`), using the
  business's immutable IANA `TimeZoneId` (default `Africa/Cairo`, validated against TZDB). The browser's zone is never used.
- **Working hours are wall-clock times** converted with `AtLeniently` (a skipped local time moves forward by the gap,
  an ambiguous time takes the later occurrence) and measured in **real elapsed time**: on the spring-forward day
  01:00–04:00 is two real hours, on fall-back day 00:30–03:00 is three and a half, and neither produces duplicate or
  impossible start times.
- "Today" for the max-advance rule and for dashboards is the **business-local** date (23:30 UTC is already tomorrow in Cairo).
- The 15-minute grid holds on the UTC axis because every supported zone offset is a multiple of 15 minutes (verified with
  `Asia/Kolkata`).
- API instants are ISO-8601 UTC with `Z`; responses that people read also carry the business-local date and `HH:mm`.
- Emails format dates from fixed Arabic/English name tables rather than culture data, so output is identical on hosts
  without ICU.

## Consequences
- The calculator is a pure function tested exhaustively, including both DST transitions and a half-hour zone.
- Time zone and slug are immutable after business creation, which removes the "what happens to existing appointments if
  the zone changes" problem.
- Intervals that cross midnight are not supported (a working interval belongs to one local date).
