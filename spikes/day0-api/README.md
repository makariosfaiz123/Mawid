# Day-0 spike — can the free host run Mawid?

A **throwaway** ASP.NET Core 10 API (not part of `Mawid.sln`) that proves, in about an hour, that the free hosting plan
can run what Mawid needs, *before* the real backend is deployed. Spec: [`docs/spec/08-deployment-and-day0.md`](../../docs/spec/08-deployment-and-day0.md).
Record the outcome in [`docs/day0-results.md`](../../docs/day0-results.md).

> It returns detailed error messages on purpose (easier diagnosis). **Delete the site from the host when you are done**
> and put the real API there instead — the free plan has only one website.

## Endpoints

| Endpoint | Proves |
|---|---|
| `GET /health` | The app starts and answers with no dependency |
| `GET /diag` | Runtime/OS, memory (working set), GC mode, uptime, forwarded headers, NodaTime vs `TimeZoneInfo` conversion of `2026-11-02 10:00 Africa/Cairo` → `08:00Z` |
| `GET /db` | EF Core migration on the host's SQL Server (DDL rights, connection string, compatibility level), insert, `@@VERSION`, row count |
| `GET /cors` | CORS for the origins in `Cors__AllowedOrigins__N` |
| `GET /outbound` | General outbound HTTPS (`https://example.com`) |
| `POST /email-test?to=you@gmail.com` | One real email through Brevo's HTTP API |
| `GET /signalr.html` + `/hubs/echo` | Which SignalR transport works: default negotiation, forced WebSockets, SSE only, Long Polling only (the server reports the transport it actually sees) |

## 1. Try it locally first

```powershell
# SQL Server must be running (docker compose from the repo root starts one: `docker compose up db`)
$env:ConnectionStrings__Default = "Server=localhost,1433;Database=Day0;User Id=sa;Password=Mawid_Dev#2026;TrustServerCertificate=True;Encrypt=False"
$env:Cors__AllowedOrigins__0 = "http://localhost:3000"
dotnet run --project spikes/day0-api --urls http://localhost:5300
./spikes/day0-api/check.ps1 -BaseUrl http://localhost:5300
```

In Docker (SQL Server + the spike, needs Docker Desktop with ≥ 2 GB RAM):

```bash
docker compose -f spikes/day0-api/docker-compose.yml up --build      # spike on http://localhost:5300
```

Open <http://localhost:5300/signalr.html> and press **Run all**.

## 2. Publish for the host (MonsterASP.NET runs IIS on Windows)

From the repository root:

```powershell
dotnet publish spikes/day0-api -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o spikes/day0-api/publish
```

Upload the **contents** of `spikes/day0-api/publish` to the website's root folder (Web Deploy or FTP, whichever the
control panel offers — note which one works, it is check #7).

## 3. Configure the host

Settings are read from environment variables **or** an `appsettings.Production.json` placed next to `Day0Api.dll`.
Try the control panel's environment-variable feature first; if it has none, use the file. **Which one works is a finding
to record.** (Never commit that file; this one contains secrets.)

```json
{
  "ConnectionStrings": {
    "Default": "Server=<server>;Database=<database>;User Id=<user>;Password=<password>;TrustServerCertificate=True"
  },
  "Cors": { "AllowedOrigins": [ "http://localhost:3000", "https://<your-app>.vercel.app" ] },
  "Brevo": { "ApiKey": "<brevo v3 api key>", "SenderEmail": "<a sender you verified in Brevo>" }
}
```

Equivalent environment variables: `ConnectionStrings__Default`, `Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`,
`Brevo__ApiKey`, `Brevo__SenderEmail`. Use the host's **Website → Database** page for the connection details, and ask
support to activate HTTPS for the site (check #2).

## 4. Run the checks

```powershell
./spikes/day0-api/check.ps1 -BaseUrl https://<name>.runasp.net -Origin http://localhost:3000,https://<your-app>.vercel.app -EmailTo you@gmail.com
```

Then open `https://<name>.runasp.net/signalr.html` → **Run all** (check #6), wait ~30 minutes and run `check.ps1` again to
see the cold-start latency (check #9), and fill in [`docs/day0-results.md`](../../docs/day0-results.md) — or paste the
output to Claude Code and ask it to fill the file in.

For check #7 (deploy from GitHub Actions) use the manual workflow `deploy-backend.yml` once the real API is ready, or
record "manual zip upload via `scripts/publish.ps1`" if the host offers no automated deployment.

## Decision rule

Checks **1–5, 8 and 10 must pass** to stay on MonsterASP.NET. Otherwise stop and report the results: the fallback is
Azure (needs a card; free SQL pauses after an hour idle) or PostgreSQL on a free provider. The backend itself is
host-agnostic, so a failed check changes the hosting plan, not the architecture.
