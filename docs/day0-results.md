# Day-0 results

Fill this in after running the spike on the real host (see [`spikes/day0-api/README.md`](../spikes/day0-api/README.md)).
The findings are applied in B6/B7/B13 and in `DECISIONS.md → Assumptions made` as soon as this file exists with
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
| 3 | `/db`: EF migration succeeds on the host's SQL Server | yes | PASS | SQL Server 2025 (RTM-CU11, 17.0.5065.9) **Express Edition**, Windows Server 2025; compatibility level **170**; migration `Day0Init` applied, insert ok (1.6 s). The first attempt failed with `Login failed` because of a wrong password in the host's settings file; setting `ConnectionStrings__Default` as a panel environment variable (Local access string) fixed it. |
| 4 | Outbound HTTPS sends an email | yes | PASS | Brevo was blocked (manual account review wants an own domain, site and privacy policy) and SMTP2GO refuses Gmail sign-ups, so the sender uses the Gmail API (`Email:Provider=Gmail`, see DECISIONS.md). `POST /email-test-gmail` on the host returned 200 in ~0.8 s and the message landed in the inbox (2026-12-23). OAuth app is published to production so the refresh token does not expire after 7 days. |
| 5 | `/cors` works from `http://localhost:3000` **and** from a Vercel origin | yes | TODO | `http://localhost:3000`: PASS (`Access-Control-Allow-Origin` echoed). Vercel origin: not tested (no Vercel site yet; the host's allowed list contains only localhost). |
| 6 | SignalR transport reached | no | PASS | default negotiation chose **WebSockets** · WebSockets: PASS · SSE: PASS · Long Polling: PASS (all four tests of `signalr.html` passed from a real browser) |
| 7 | Deploy from GitHub Actions (Web Deploy/FTP) | no | PASS | `deploy-backend.yml` pushed the real API with Web Deploy on 2026-12-26: about 12 s for 47 MB, old spike files removed, `/health` and `/health/ready` OK right after. The AppOffline rule works, so there were no locked DLLs. |
| 8 | Memory: working set stays well under 200 MB after several requests | yes | PASS | working set 135.9 MB (private 56.2 MB) after ~60 requests plus a few failing `/db` calls; workstation GC (`isServerGc=false`) |
| 9 | Idle behavior: request after ~30 min idle — latency recorded | info | TODO | first `/health` after a long idle (days): ~2.3 s, process had just started (`uptimeSeconds=0`); a later first call: 1.2 s; warm: ~80 ms. A 30-minute idle run and the effect of `keepalive.yml` are not measured yet. Database wake-up time unknown (DB not reachable yet). |
| 10 | NodaTime tz conversion correct on the host | yes | PASS | `/diag` → `timeZone.nodaTime` = `2026-11-02T08:00:00Z`, same as `TimeZoneInfo` |

Host runtime seen by `/diag`: .NET 10.0.16, Windows Server 2022 (10.0.20348), 8 logical processors, x64 process, `Production` environment.

## Configuration delivery (finding for B6/B13)

How could settings be supplied on this host? (This decides how `deploy-backend.yml` ships production settings.)

- Environment variables from the control panel: **works** (Website → Scripting → Environment variables, then Restart application; a panel variable overrides the settings file, and `ConnectionStrings__Default` fixed the database login)
- `appsettings.Production.json` next to the DLL: **works** (before the fix, CORS origins and the database connection came from a settings file on the host: the panel's variable list was empty; the exact file name was not confirmed)
- Notes: use panel environment variables for secrets (connection string, JWT/manage-token/jobs keys, Gmail OAuth client id/secret/refresh token): they are not stored in deployed files and override the file. Use the **Local** connection string for a site hosted on MonsterASP (the Remote one is for outside connections). Repeated logins with a wrong password can get the site's IP blocked, so fix credentials before retrying.

## Other findings

Anything that changes the design — copy each into `DECISIONS.md → Assumptions made`. Examples to look for:

- SignalR limited to SSE/Long Polling (WebSockets blocked)? **No — WebSockets works.**
- `Forwarded` headers: `/diag` shows the real client IP in `forwarded.remoteIp` with empty `X-Forwarded-For`/`X-Forwarded-Proto` and `scheme=https`. So the host passes the real client IP directly. A client-sent `X-Forwarded-For` is passed through unchanged (checked 2026-12-23 with a fake address), so the API must ignore that header or visitors could dodge the rate limits.
- Is the site/database suspended after inactivity, and how long does the first request take? Site: the process restarts after long idle, first request ~2 s. Database: TODO.
- IIS answers `411` to a POST without a `Content-Length` header, even when there is no body. Browsers and `HttpClient` send it; `curl -X POST` does not, so use `--data ''`.
- Time to wake the database after idle (`/db` latency after idle): TODO

## Decision

**Rule:** checks 1–5, 8 and 10 must pass to stay on MonsterASP.NET.

- Outcome: stay on MonsterASP.NET so far — checks 1, 2, 3, 4 (Gmail API), 6, 7, 8 and 10 pass; the Vercel half of 5 and check 9 are still open. No reason to leave MonsterASP.NET so far.
- Reason:
