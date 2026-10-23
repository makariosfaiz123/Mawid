# 00 — Product Overview

## One-liner
**Mawid (موعد)** gives every small business (salon, barber, clinic, tutoring center, court) a public booking page where customers see only free times and book in seconds, and a dashboard where the owner manages services, staff, schedules, and appointments.

## Problem
Small businesses book by WhatsApp, phone, or paper. Result: double bookings, no-shows, and the owner stuck replying to messages. Mawid removes the back-and-forth and prevents double booking by design.

## Actors
- **Owner** — registers, creates one business, configures services/staff/hours, sees and manages appointments, can book manually.
- **Customer (guest)** — no account. Opens `/b/{slug}`, picks service → staff (or "any") → date → time, enters name/phone/email, receives a confirmation email with a link to view or cancel.
- **System** — sends reminders 24 h before, keeps data consistent, pushes real-time updates.

## Core journeys
1. **Owner onboarding:** register → create business (name, slug, phone, address; time zone default `Africa/Cairo`) → add services → add staff → set each staff member's weekly hours and services → share the link.
2. **Customer booking:** open page → choose service → choose staff or "any available" → pick a day (only days with free slots enabled) → pick a time → enter details → confirm → success page + email.
3. **Customer cancel:** open the link from the email → see details → cancel if still before the cutoff.
4. **Owner daily use:** open dashboard → see today's appointments → mark completed / no-show → cancel if needed → add a manual booking for a phone/walk-in customer.
5. **Real time:** while a customer looks at times, a slot taken by someone else disappears without refresh; the owner sees new bookings appear instantly with a toast.

## MVP scope
**In:** everything above, bilingual Arabic/English with RTL, fully responsive, demo seed data, reminders, outbox emails, rate limiting, OpenAPI docs, tests, CI.
**Out (phase 2):** payments/deposits (Paymob), staff logins, customer accounts, SMS/WhatsApp, recurring bookings, multiple branches, analytics beyond the simple summary.

## Product rules
See `DECISIONS.md` (rules 1–17). Key numbers: min notice **120 min**, max advance **60 days**, cancellation cutoff **240 min**, slot grid **15 min**, max **3** upcoming bookings per phone per business.

## Non-functional requirements
- **Free tier, no card.** Runs on ~256 MB RAM, 1 GB database, a host that may idle.
- **Sleep-proof.** First request after idle may take ~30 s; the system must remain correct (idempotent retries, no lost emails, no reliance on a timer inside the API process).
- **Correctness first.** Two people can never hold the same staff time; DST and time zones handled; owner data isolated per business.
- **Responsive.** Everything usable from 320 px to 1920 px; touch targets ≥ 44 px.
- **Bilingual.** Arabic default with RTL logical properties; English second.
- **Portfolio quality.** Clean architecture, meaningful tests, documented decisions, live demo with demo credentials.

## Glossary
- **Slot:** a 15-minute cell on a staff member's timeline. A booking of duration D occupies D/15 slots.
- **Candidate start:** a start time the calculator proposes for a service of duration D.
- **Business-local time:** wall-clock time in the business's IANA time zone. Customers always see business-local time.
- **Outbox:** table of emails to send; written in the same transaction as the booking so no email is lost.
