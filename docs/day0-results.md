# Day-0 results

Fill this in after running the spike on the real host (see [`spikes/day0-api/README.md`](../spikes/day0-api/README.md)).
Claude Code applies the findings in B6/B7/B13 and in `DECISIONS.md → Assumptions made` as soon as this file exists with
real results — so **leave the status column as `TODO` for anything you did not test**.

- **Date:** 2026-12-20 (spike deployed 2026-10-24; first partial run of the checks)
- **Host:** MonsterASP.NET free plan (site `mawid-day0.runasp.net`)
- **Spike URL:** https://mawid-day0.runasp.net
- **Free-plan limits re-checked on:** TODO (RAM, DB size, email, HTTPS, deployment — plans change)

## Checks

Status: `PASS` · `FAIL` · `TODO` (not tested yet) · `N/A`.

| # | Check | Required | Status | Notes / measured value |
|---|---|---|---|---|
| 1 | API deploys and `/health` answers on `https://<name>.runasp.net` | yes | PASS | HTTP 200 `ok` |
| 2 | HTTPS works for the API (after the support ticket if needed) | yes | PASS | served over https; plain http answers 307 to https. ticket opened: unknown · activated: yes |
| 3 | `/db`: EF migration succeeds on the host's SQL Server | yes | FAIL | `SqlException: Login failed for user '<db user>'` (each attempt takes ~60 s). A connection string **is** delivered to the app and the server is reached; authentication is rejected, so most likely a wrong or badly escaped password in the host config. This does not yet say anything about DDL rights, SQL Server version or compatibility level: **re-run after fixing the credentials**. |
| 4 | Outbound HTTPS to Brevo sends an email | yes | TODO | General outbound HTTPS works (`/outbound` → example.com 200 in ~150 ms). `Brevo__ApiKey` / `Brevo__SenderEmail` are **not configured** on the host (`/email-test` answers "not configured"), so no email was sent. |
| 5 | `/cors` works from `http://localhost:3000` **and** from a Vercel origin | yes | TODO | `http://localhost:3000`: PASS (`Access-Control-Allow-Origin` echoed). Vercel origin: not tested (no Vercel site yet; the host's allowed list contains only localhost). |
| 6 | SignalR transport reached | no | PASS | default negotiation chose **WebSockets** · WebSockets: PASS · SSE: PASS · Long Polling: PASS (all four tests of `signalr.html` passed from a real browser) |
| 7 | Deploy from GitHub Actions (Web Deploy/FTP) | no | TODO | the spike was uploaded manually (FTP script `upload.ps1`); the Actions workflow has not run (no GitHub remote yet) |
| 8 | Memory: working set stays well under 200 MB after several requests | yes | PASS | working set 135.9 MB (private 56.2 MB) after ~60 requests plus a few failing `/db` calls; workstation GC (`isServerGc=false`) |
| 9 | Idle behavior: request after ~30 min idle — latency recorded | info | TODO | first `/health` after a long idle (days): ~2.3 s, process had just started (`uptimeSeconds=0`); a later first call: 1.2 s; warm: ~80 ms. A 30-minute idle run and the effect of `keepalive.yml` are not measured yet. Database wake-up time unknown (DB not reachable yet). |
| 10 | NodaTime tz conversion correct on the host | yes | PASS | `/diag` → `timeZone.nodaTime` = `2026-11-02T08:00:00Z`, same as `TimeZoneInfo` |

Host runtime seen by `/diag`: .NET 10.0.16, Windows Server 2022 (10.0.20348), 8 logical processors, x64 process, `Production` environment.

## Configuration delivery (finding for B6/B13)

How could settings be supplied on this host? (This decides how `deploy-backend.yml` ships production settings.)

- Environment variables from the control panel: TODO (works / not available)
- `appsettings.Production.json` next to the DLL: TODO (works / not tested)
- Notes: settings **are** reaching the app (`Cors:AllowedOrigins` and the database user come from host configuration, the code has no defaults for them), but it is not recorded yet whether they came from panel environment variables or a file. Fill in which one was used.

## Other findings

Anything that changes the design — copy each into `DECISIONS.md → Assumptions made`. Examples to look for:

- SignalR limited to SSE/Long Polling (WebSockets blocked)? **No — WebSockets works.**
- `Forwarded` headers: `/diag` shows the real client IP in `forwarded.remoteIp` with empty `X-Forwarded-For`/`X-Forwarded-Proto` and `scheme=https`. So the host passes the real client IP directly; rate limiting can use the connection IP and must not depend on forwarded headers.
- Is the site/database suspended after inactivity, and how long does the first request take? Site: the process restarts after long idle, first request ~2 s. Database: TODO.
- Time to wake the database after idle (`/db` latency after idle): TODO

## Decision

**Rule:** checks 1–5, 8 and 10 must pass to stay on MonsterASP.NET.

- Outcome: TODO — checks 1, 2, 8 and 10 pass; 3 (database login) and 4 (Brevo not configured) are blocked by host configuration, and 5 still needs a Vercel origin. No reason yet to leave MonsterASP.NET.
- Reason:
