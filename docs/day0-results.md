# Day-0 results

Fill this in after running the spike on the real host (see [`spikes/day0-api/README.md`](../spikes/day0-api/README.md)).
Claude Code applies the findings in B6/B7/B13 and in `DECISIONS.md → Assumptions made` as soon as this file exists with
real results — so **leave the status column as `TODO` for anything you did not test**.

- **Date:** TODO
- **Host:** MonsterASP.NET free plan (site `TODO.runasp.net`)
- **Spike URL:** TODO
- **Free-plan limits re-checked on:** TODO (RAM, DB size, email, HTTPS, deployment — plans change)

## Checks

Status: `PASS` · `FAIL` · `TODO` (not tested yet) · `N/A`.

| # | Check | Required | Status | Notes / measured value |
|---|---|---|---|---|
| 1 | API deploys and `/health` answers on `https://<name>.runasp.net` | yes | TODO | |
| 2 | HTTPS works for the API (after the support ticket if needed) | yes | TODO | ticket opened: · activated: |
| 3 | `/db`: EF migration succeeds on the host's SQL Server | yes | TODO | SQL Server version: · compatibility level: |
| 4 | Outbound HTTPS to Brevo sends an email | yes | TODO | `/outbound`: · email arrived in inbox: · Brevo daily limit seen: |
| 5 | `/cors` works from `http://localhost:3000` **and** from a Vercel origin | yes | TODO | |
| 6 | SignalR transport reached | no | TODO | default negotiation chose: · WebSockets: · SSE: · Long Polling: |
| 7 | Deploy from GitHub Actions (Web Deploy/FTP) | no | TODO | method that worked (Web Deploy / FTP / manual zip): |
| 8 | Memory: working set stays well under 200 MB after several requests | yes | TODO | working set after ~30 requests: MB |
| 9 | Idle behavior: request after ~30 min idle — latency recorded | info | TODO | first `/health` after idle: s · warm: ms · kept warm by `keepalive.yml`? |
| 10 | NodaTime tz conversion correct on the host | yes | TODO | `/diag` → `timeZone.nodaTime` must be `2026-11-02T08:00:00Z` |

## Configuration delivery (finding for B6/B13)

How could settings be supplied on this host? (This decides how `deploy-backend.yml` ships production settings.)

- Environment variables from the control panel: TODO (works / not available)
- `appsettings.Production.json` next to the DLL: TODO (works / not tested)
- Notes (e.g. variable naming, restart needed after changing settings):

## Other findings

Anything that changes the design — copy each into `DECISIONS.md → Assumptions made`. Examples to look for:

- SignalR limited to SSE/Long Polling (WebSockets blocked)?
- `Forwarded` headers: does `/diag` show the real client IP in `forwarded.remoteIp`, or the proxy's? (rate limiting needs the client IP)
- Is the site/database suspended after inactivity, and how long does the first request take?
- Time to wake the database after idle (`/db` latency after idle):

## Decision

**Rule:** checks 1–5, 8 and 10 must pass to stay on MonsterASP.NET.

- Outcome: TODO (stay on MonsterASP.NET / fall back to Azure SQL free / fall back to PostgreSQL on a free provider)
- Reason:
