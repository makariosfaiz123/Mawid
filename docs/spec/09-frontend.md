# 09 — Frontend Plan (phase by phase)

Built **one phase per prompt**. After each phase the owner runs it in the browser and approves before the next starts. The backend is already finished and documented in `docs/openapi.json`.

## Global rules
- Next.js (latest stable, App Router), TypeScript `strict`, Tailwind, shadcn/ui, TanStack Query, React Hook Form + Zod, next-intl, `@microsoft/signalr`, GSAP + `@gsap/react` (light use only).
- **Typed API client** generated from `docs/openapi.json` with `openapi-typescript` + `openapi-fetch` (`npm run api:generate`). No hand-written API types.
- **i18n:** locales `ar` (default) and `en`, route prefix `/{locale}`, `dir` set on `<html>`. Use **logical properties** (`ms-`, `me-`, `ps-`, `pe-`, `start-`, `end-`, `text-start`) — never `left/right` utilities. Mirror directional icons in RTL. Fonts via `next/font` (an Arabic family such as IBM Plex Sans Arabic or Cairo; Inter for Latin).
- **Times:** always display in the **business** time zone (`timeZoneId` from the API) with `Intl.DateTimeFormat`; never the browser's zone.
- **Responsive, mobile-first:** verify at 320, 360, 390, 768, 1024, 1440, 1920. No horizontal scroll at 320. Touch targets ≥ 44 px. Use `dvh` not `vh`. Tables become cards on mobile. Time-slot picker is a bottom sheet on mobile.
- **Motion:** GSAP only for meaningful, small animations (hero, step transitions, list reveals). Animate `transform`/`opacity` only; respect `prefers-reduced-motion`; use `gsap.matchMedia()` to tone down on mobile.
- **Cold-start UX:** on app load send `GET /health` in the background (no DB). If an API call is pending > 3 s show a friendly "waking up the server…" banner; TanStack Query retries with backoff (3 tries). Booking POST always sends an `Idempotency-Key` generated once per attempt and reused on retries.
- **Realtime is optional:** connect to hubs, `onreconnected` → refetch; if the connection fails the UI still works.
- **Errors:** map API `code` to localized messages; never show raw `detail` to users. Handle `slot_taken` by refreshing slots and explaining kindly.
- **Accessibility:** semantic HTML, visible focus, keyboard-operable pickers, `aria-live` for toasts and slot refresh, contrast AA, labels on every input.
- **Auth (owner):** Next.js server (route handlers / server actions) calls the API, stores access + refresh tokens in **httpOnly, Secure, SameSite=Lax cookies**, refreshes on 401, and exposes a short-lived access token to the client only for the owner SignalR connection. Protect `/{locale}/dashboard/**` with the framework's current request-interception mechanism (check the installed Next.js version's docs: `middleware` vs `proxy`).
- **Env:** `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_SITE_URL`. Never expose secrets to the client.
- **Quality:** ESLint + Prettier, `tsc --noEmit` clean, `npm run build` clean, no `any`, no console errors in the browser.
- **Design:** clean, friendly, trustworthy; neutral palette + one accent; light and dark themes via CSS variables; generous spacing; skeleton loaders instead of spinners; empty states with illustrations or icons.

## Phases

### F0 — Scaffold
Create `frontend/`, tooling, shadcn init, theme tokens, fonts, next-intl (ar/en) with a language switcher, RTL verified, API client generation + a typed `apiClient` wrapper (base URL, error → `ApiError` with `code`), health warm-up + "waking" banner component, TanStack Query provider, simple landing page (`/`): what Mawid is, CTA "Try the demo salon" → `/b/demo-salon`, CTA "For business owners" → register. Add the frontend job to `ci.yml`.
**Accept:** `npm run dev` shows the landing page in ar and en with correct direction; `npm run build` passes; warm-up call hits the local API; layout fine at 320 px.

### F1 — Public booking flow
Route `/{locale}/b/[slug]`: business header (name, address, phone, open/closed state), stepper **Service → Staff (or "Any available") → Date → Time → Details → Review**. Date picker marks only days returned by `availability/days` (fetch the visible month). Time slots from `availability/slots`, refreshed on `SlotsChanged`. Details form with Zod (name, Egyptian mobile, email), consent text. Submit with idempotency key; handle `slot_taken`, `outside_booking_window`, `too_many_upcoming_bookings`, `business_inactive`. Success page with summary and "Add to calendar" (.ics generated client-side) and manage link. Manage page `/{locale}/b/[slug]/manage/[id]` reads the token from `location.hash`, shows details, cancels with confirmation and respects `canCancel`. Server-render the business info; client-render the interactive parts.
**Accept:** full booking against the seeded demo business works in ar and en, on 360 px and 1440 px; two browser tabs: booking in one removes the slot in the other without refresh; confirmation email visible in API logs (Fake sender) or real inbox; cancel works.

### F2 — Owner auth & shell
Register/login pages (Zod), forgot-password and `/{lang}/reset-password#token=…` pages (the emailed link opens the second one), BFF cookie handlers, refresh logic, logout, route protection, onboarding wizard (create business: name, slug with availability hint, phone, address) shown when `hasBusiness=false`, dashboard layout (sidebar on desktop, bottom navigation on mobile), copyable public link.
**Accept:** register → onboarding → empty dashboard; refresh token rotation works across tab reloads; logout clears cookies; unauthenticated access redirects to login.

### F3 — Owner management
Services CRUD (duration select in 15-min steps, price), staff CRUD with service assignment, **weekly hours editor** (per day multiple intervals, "copy to other days"), time-off manager (shows `conflictingAppointmentIds` warning), business settings (rules, active toggle), share link + QR (client-side, small dependency or SVG).
**Accept:** owner can configure a business from zero and the public page immediately reflects it; archiving guards show the `has_upcoming_appointments` message.

### F4 — Owner appointments
Day and week views (list-first on mobile, grid on desktop), filters (staff, status), appointment drawer with cancel (reason) / complete / no-show, manual booking dialog (reuses the slot picker with bypass rules), realtime updates with toasts via the owner hub, dashboard summary cards + simple charts (CSS or a tiny library), optimistic updates with `rowVersion` conflict handling.
**Accept:** a booking made on the public page appears for the owner live; status actions work; manual booking respects conflicts.

### F5 — Polish
GSAP animations, accessibility pass (keyboard, screen-reader labels, focus management), responsive audit across the listed widths, dark mode check, SEO (metadata, Open Graph per business page), not-found/error pages, empty/loading states, Playwright smoke tests (booking flow, owner login, cancel).
**Accept:** Lighthouse mobile ≥ 90 for performance and ≥ 95 for accessibility on the booking page (report actual numbers); Playwright green.

### F6 — Ship
Deploy to Vercel (root directory `frontend`, env vars), update API `Cors__AllowedOrigins` and `App__PublicWebBaseUrl`, run `scripts/smoke` against production, record a 60–90 s demo video script, add screenshots/GIF to README, write CV bullets (3–4 lines), final checklist.
**Accept:** live URL works end-to-end from a phone; email arrives; reminders job verified once manually.
