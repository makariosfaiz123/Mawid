# ADR-004: Auth — JWT with rotating refresh tokens, guest HMAC links, BFF cookies on the frontend

**Status:** accepted

## Context
Owners need a secure session; customers have no account yet must be able to view and cancel their own booking from an
email link. Tokens must not be stealable from browser storage, and a leaked link must not expose other customers.

## Decision
- **Owners:** ASP.NET Core Identity (lockout: 5 failures → 5 minutes) plus an HS256 access token valid for 15 minutes
  (claims: `sub`, `email`, `name`, `role=Owner`, `jti`; **no business id claim** — the business is resolved per request
  from the user id, so a token can never name someone else's business).
- **Refresh tokens:** 64 random bytes, returned once, stored only as a SHA-256 hash, valid 7 days. Every refresh
  **rotates** the token (a compare-and-set on `RevokedAtUtc`, so two parallel refreshes cannot both succeed). Presenting
  an already-revoked token is treated as theft and revokes **all** of the user's active tokens (reuse detection).
- **Guests:** `manageToken = Base64Url(HMACSHA256(key, appointmentId))`, nothing stored. It is verified in constant time
  *before* any lookup, sent as `X-Manage-Token`, and travels in the URL **fragment** of the email link so it never reaches
  a server or proxy log. Rotating the key invalidates every outstanding link (documented, acceptable for the MVP).
- **Frontend (later phase):** the Next.js server keeps access and refresh tokens in httpOnly, Secure, SameSite=Lax
  cookies (BFF) and only hands a short-lived access token to the browser for the owner SignalR connection. The API itself
  never sets cookies. SignalR accepts `?access_token=` only on `/hubs/*` paths.
- **Tenancy:** repositories take the business id explicitly; an id from another business behaves as `404`, never `403`.

## Consequences
- Stolen refresh tokens are detected on first reuse; the cost is that a benign double-submit of the same refresh token
  can end a session, so the frontend must serialize refresh calls.
- Access tokens cannot be revoked before they expire (15 minutes); the refresh path is where revocation happens.
- Owner-hub connections close when their access token expires and must reconnect with a fresh one.
- No password reset or email verification in the MVP (out of scope, documented).
