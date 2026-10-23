# 08 — Deployment, CI/CD & the Day-0 Spike

## Local run
`docker-compose.yml`:
- `db`: `mcr.microsoft.com/mssql/server:2022-latest`, `ACCEPT_EULA=Y`, `MSSQL_SA_PASSWORD` from `.env`, volume for data, port `1433`, healthcheck using `/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$$MSSQL_SA_PASSWORD" -Q "SELECT 1"`.
- `api`: builds `backend/Dockerfile`, waits for `db` healthy, port `8080`, env from `.env` (migrations on, demo seed on, `Email__Provider=Fake`).
`.env.example` lists every key from `01-architecture.md` with placeholders. Document in README: SQL Server image needs ≥ 2 GB RAM for Docker Desktop.

`backend/Dockerfile`: multi-stage — `mcr.microsoft.com/dotnet/sdk:10.0` to restore/publish, `mcr.microsoft.com/dotnet/aspnet:10.0` runtime, run as the non-root `app` user, `ASPNETCORE_HTTP_PORTS=8080`.

## Production topology
```
Browser ──> Vercel (Next.js, Hobby) ──> MonsterASP.NET free: ASP.NET Core API (IIS) + MSSQL DB (EU)
GitHub Actions cron ──> /health (every 10 min)  and  /internal/jobs/run (hourly)
API ──HTTPS──> Brevo (email)
```
MonsterASP free plan facts to respect (from their official free-hosting page, Oct 2026): 1 website, 5 GB storage, 256 MB dedicated RAM, 1 database of 1 GB (SQL Server 2025), free `*.runasp.net` subdomain only, **cannot send email**, HTTPS enabled by support ticket, manual GitHub pull/publish (auto-deploy on push is paid), intended for testing/learning with no guarantees. Their forum also states they may take measures against inactive free sites/databases, and runasp.net was once blocked by Google — hence the keep-alive ping and the demo video in the README. Everything about the app must tolerate these limits, and the limits must be re-checked in Day-0 because free plans change.

### Publishing the API for IIS
`dotnet publish backend/src/Mawid.Api -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o publish`. Config is supplied by a generated `appsettings.Production.json` (from GitHub secrets in CI, or by hand) — never committed. Apply Day-0 findings on how environment variables/config are best delivered on that host.

## GitHub Actions
- **`ci.yml`** — on push/PR: setup .NET (from `global.json`), restore, build `-c Release` with `ContinuousIntegrationBuild=true`, test with Testcontainers (Docker available on `ubuntu-latest`), regenerate `docs/openapi.json` and fail on `git diff --exit-code docs/openapi.json`, upload test results. A frontend job (lint, typecheck, build) is added in F0.
- **`keepalive.yml`** — `schedule: '*/10 * * * *'` + `workflow_dispatch`; runs only if repository variable `API_BASE_URL` is set; `curl -fsS --retry 3 --retry-delay 10 --max-time 90 "$API_BASE_URL/health"`.
- **`jobs.yml`** — `schedule: '7 * * * *'` + `workflow_dispatch`; `curl -fsS -X POST --max-time 120 -H "X-Job-Key: $JOBS_KEY" "$API_BASE_URL/internal/jobs/run"`; secret `JOBS_KEY`.
- **`deploy-backend.yml`** — `workflow_dispatch` only until Day-0 proves the method. Builds, generates `appsettings.Production.json` from secrets, publishes, and deploys using the method found in Day-0 (Web Deploy with the host's publish credentials, FTP/SFTP, or a zip for manual upload via `scripts/publish.ps1`). Secrets are named in `MANUAL-STEPS.md`.

## Day-0 spike (do this after the backend works locally and before the first deployment)
Goal: prove the free host can run what we designed, in about an hour, before the first deployment. The backend is host-agnostic (Docker + SQL Server), so a failed check changes the hosting plan, not the code architecture.

### What to build (`spikes/day0-api/`, a tiny separate ASP.NET Core 10 project, NOT part of `Mawid.sln`)
| Endpoint | Purpose |
|---|---|
| `GET /health` | returns `ok` without any dependency |
| `GET /diag` | runtime version, OS, process working set (MB), GC settings, UTC now, forwarded headers, NodaTime conversion of `2026-11-02 10:00 Africa/Cairo` → UTC and the same via `TimeZoneInfo` |
| `GET /db` | EF Core: `Database.MigrateAsync()` on a tiny `Day0Check` table, insert a row, return `SELECT @@VERSION` and the row count (tests DDL rights, connection string, EF/SQL Server compatibility level) |
| `GET /cors` | JSON response with CORS enabled for `Cors__AllowedOrigins__N` |
| `/hubs/echo` + `wwwroot/signalr.html` | SignalR echo hub and a page that connects (a) with default negotiation and (b) forced WebSockets, printing the transport actually used |
| `POST /email-test?to=` | sends one email via Brevo's HTTP API (`Brevo__ApiKey`, `Brevo__SenderEmail`) and returns the status |
| `GET /outbound` | HTTPS GET to `https://example.com` to prove general outbound HTTPS |
Plus `spikes/day0-api/README.md` with the exact publish command and what to configure.

### Checks and decisions (record in `docs/day0-results.md`: PASS / FAIL / notes)
| # | Check | Required | If it fails |
|---|---|---|---|
| 1 | API deploys and `/health` answers on `https://<name>.runasp.net` | yes | choose another host |
| 2 | HTTPS works for the API (after the support ticket if needed) | yes | Vercel cannot call it → fallback |
| 3 | `/db`: EF migration succeeds on the host's SQL Server | yes | fallback Azure SQL free / PostgreSQL |
| 4 | Outbound HTTPS to Brevo sends an email | yes | try another HTTPS email API; if all outbound is blocked → fallback |
| 5 | `/cors` works from `http://localhost:3000` and from a Vercel origin | yes | fix config |
| 6 | SignalR transport reached | no | WebSockets preferred; SSE/LongPolling accepted (record which) |
| 7 | Deploy from GitHub Actions (Web Deploy/FTP) | no | otherwise manual zip upload via `scripts/publish.ps1` |
| 8 | Memory: working set stays well under 200 MB after several requests | yes | trim dependencies / flags |
| 9 | Idle behavior: request after ~30 min idle — latency recorded; `keepalive.yml` keeps it warm | info | adjust ping interval |
| 10 | NodaTime tz conversion correct on the host | yes | embed tz data (it is bundled with NodaTime) |

**Decision rule:** checks 1–5, 8, 10 must pass to stay on MonsterASP. Otherwise stop and report to the owner with the fallback plan: Azure (needs a card) or PostgreSQL on a free provider. Findings that change the design (for example SignalR limited to SSE, how config must be delivered) are copied into `DECISIONS.md → Assumptions made` and applied in B6/B7/B13.

## Documentation deliverables (B14)
`README.md`: badges, one-paragraph pitch, live demo links + demo credentials (`demo@mawid.app` / the password from the seed), screenshots/GIF placeholders, features, tech stack, **Mermaid** architecture and ER diagrams, run locally (`docker compose up`), run tests, API docs link (Scalar), free-tier notes ("first request may take ~30 s while the free server wakes"), project structure, roadmap.

`docs/adr/` (short, one page each, Context → Decision → Consequences):
1. **001** Onion architecture with ports in Application
2. **002** SQL Server + `AppointmentSlots` PK to prevent double booking
3. **003** Sleep-proof design: outbox + idempotent jobs triggered externally; `/health` without DB
4. **004** Auth: JWT + rotating refresh with reuse detection; guest HMAC links; BFF cookies on the frontend
5. **005** Time: UTC storage, NodaTime tz, business-local display, DST handling
6. **006** Idempotency-Key and retry strategy for cold starts

## Scripts
`scripts/smoke.ps1` (primary, Windows) and `scripts/smoke.sh`: take `API_BASE_URL`, run the full flow with `Invoke-RestMethod` / `curl` + `jq`-free parsing, print PASS/FAIL per step and exit non-zero on failure. `scripts/publish.ps1`: publish + zip for manual upload.
