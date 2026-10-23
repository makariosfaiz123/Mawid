# 05 — Auth & Security

## Identity setup
- `ApplicationUser : IdentityUser<Guid>` with `FullName`. Single role `Owner`, created at startup if missing; `register` assigns it.
- Options: `RequiredLength = 8`, `RequireDigit = true`, other complexity flags off; `User.RequireUniqueEmail = true`; email confirmation **not** required (MVP); lockout 5 failed attempts → 5 minutes (`account_locked`, 423).
- Register conflicts → `email_taken` (409). Wrong credentials → `invalid_credentials` (401) with the same message for unknown email and wrong password.

## Access token (JWT)
- HS256, key from `Jwt__Key` (≥ 32 bytes; startup fails if shorter), issuer/audience from config, lifetime `Jwt__AccessTokenMinutes` (15).
- Claims: `sub` (user id), `email`, `name`, role `Owner`, `jti`. **No business id claim** — the business is resolved per request by `OwnerUserId` through `ICurrentBusinessAccessor` (one DB lookup per owner request, cached for the request scope).
- `ClockSkew = 30 s`. Validate issuer, audience, lifetime, signing key.

## Refresh token
- 64 random bytes, Base64Url, returned to the client once. Stored as `SHA-256` hex in `RefreshTokens.TokenHash`.
- Lifetime 7 days. **Rotation:** every `refresh` revokes the presented token (`RevokedAtUtc`, `ReplacedByTokenId`) and issues a new pair.
- **Reuse detection:** presenting an already-revoked token revokes **all** active refresh tokens of that user and returns `refresh_token_invalid`.
- `logout` revokes the presented token. Expired/revoked tokens older than 30 days are purged by the jobs endpoint.

## Guest manage token
`HMAC-SHA256(Security__ManageTokenKey, appointmentId)` Base64Url, no storage. Sent by the client as `X-Manage-Token`. Compared with `CryptographicOperations.FixedTimeEquals`. Rotating the key invalidates every outstanding link (acceptable for MVP; document it).

## Internal jobs
`X-Job-Key` must equal `Jobs__Key` (constant-time compare). Missing/wrong → `401`. The endpoint is excluded from CORS (server-to-server only) and from OpenAPI examples.

## SignalR authentication
`/hubs/owner` uses the JWT. Browsers cannot set headers on WebSocket/SSE, so accept the token from the `access_token` query string **only for paths starting with `/hubs/`** (`JwtBearerEvents.OnMessageReceived`). Public hub is anonymous and only receives non-sensitive "slots changed" pings.

## Authorization & tenancy
- `[Authorize(Roles = "Owner")]` on every `/owner/**` controller.
- `ICurrentBusinessAccessor` returns the owner's `BusinessId` or `forbidden` if the owner has not created a business yet (except `POST /owner/business`, `GET /auth/me`).
- Repositories take `BusinessId` explicitly. A resource id from another business behaves as `not_found`. Integration tests must cover this (IDOR).

## Input & output hardening
- All input validated; request body size limited to 100 KB globally (set both `KestrelServerOptions.Limits.MaxRequestBodySize` and `IISServerOptions.MaxRequestBodySize`, because production runs in-process under IIS).
- No raw SQL with string concatenation; use EF/parameters.
- HTML in emails is built by encoding every dynamic value (`WebUtility.HtmlEncode`).
- Response headers: `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`; API never sets cookies.
- Rate limiting per `04-api.md`. Customer limit of 3 upcoming bookings per phone limits abuse.
- Booking replay protection via `Idempotency-Key`.

## Secrets inventory (never commit)
`Jwt__Key`, `Security__ManageTokenKey`, `Jobs__Key`, `Brevo__ApiKey`, database connection string, demo owner password for production, deploy credentials. Provide `.env.example` with placeholders only; `.gitignore` must exclude `.env`, `appsettings.Production.json`, `logs/`, `*.pubxml.user`, publish folders.

## Privacy
Store only what is needed: customer name, phone, email. Mask in logs. Purge sent outbox rows after 30 days (they contain email bodies with personal data).
