<#
.SYNOPSIS
  Runs the HTTP checks of the Day-0 spike against a deployed (or local) spike and prints PASS/FAIL per check.

.DESCRIPTION
  Covers checks 1, 2, 3, 4, 5, 8, 9 (latency only) and 10 of docs/spec/08-deployment-and-day0.md, plus an outbound-HTTPS diagnostic.
  SignalR (check 6) needs a browser: open <BaseUrl>/signalr.html and press "Run all".
  Paste the output into docs/day0-results.md.

.PARAMETER BaseUrl     e.g. https://yourname.runasp.net
.PARAMETER Origin      A browser origin to test CORS with (repeat the script for http://localhost:3000 and your Vercel origin).
.PARAMETER EmailTo     If set, sends one real test email through Brevo to this address.

.EXAMPLE
  ./check.ps1 -BaseUrl https://yourname.runasp.net -Origin http://localhost:3000 -EmailTo you@gmail.com
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$BaseUrl,
    [string[]]$Origin = @('http://localhost:3000'),
    [string]$EmailTo
)

$base = $BaseUrl.TrimEnd('/')
$failed = 0
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 -bor [Net.SecurityProtocolType]::Tls13 -bor [Net.SecurityProtocolType]::Tls

function Call([string]$Method, [string]$Path, [hashtable]$Headers = @{}) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $r = Invoke-WebRequest -Uri "$base$Path" -Method $Method -Headers $Headers -UseBasicParsing -TimeoutSec 120
        [pscustomobject]@{ Status = [int]$r.StatusCode; Body = $r.Content; Headers = $r.Headers; Ms = $watch.ElapsedMilliseconds }
    } catch {
        $resp = $_.Exception.Response
        $status = if ($resp) { [int]$resp.StatusCode } else { 0 }
        $body = if ($_.ErrorDetails) { $_.ErrorDetails.Message } else { $_.Exception.Message }
        [pscustomobject]@{ Status = $status; Body = $body; Headers = @{}; Ms = $watch.ElapsedMilliseconds }
    }
}

function Report([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { $script:failed++ }
    $tag = if ($Ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("{0}  {1}  {2}" -f $tag, $Name, $Detail) -ForegroundColor $(if ($Ok) { 'Green' } else { 'Red' })
}

Write-Host "Day-0 checks against $base`n" -ForegroundColor Cyan

# 1 + 2 + 9: the API answers (over HTTPS if the URL is https) and how long the first call took (cold start).
$health = Call GET '/health'
Report '#1 /health answers' ($health.Status -eq 200 -and $health.Body.Trim() -eq 'ok') "HTTP $($health.Status) in $($health.Ms) ms (first call = cold-start latency)"
Report '#2 HTTPS' ($base.StartsWith('https://') -and $health.Status -eq 200) $(if ($base.StartsWith('https://')) { 'served over https' } else { 'URL is not https: ask the host to activate HTTPS' })
$second = Call GET '/health'
Write-Host "      warm /health: $($second.Ms) ms" -ForegroundColor DarkGray

# 3: EF migration on the host's SQL Server.
$db = Call GET '/db'
if ($db.Status -eq 200) {
    $j = $db.Body | ConvertFrom-Json
    Report '#3 /db EF migration + insert' $j.ok "rows=$($j.rowCount), compatibility level=$($j.compatibilityLevel)"
    Write-Host ("      " + (($j.sqlServerVersion -split "`n")[0].Trim())) -ForegroundColor DarkGray
} else {
    Report '#3 /db EF migration + insert' $false "HTTP $($db.Status): $($db.Body)"
}

# 7: general outbound HTTPS.
$out = Call GET '/outbound'
Report 'diag outbound HTTPS to example.com (supports #4)' ($out.Status -eq 200) "HTTP $($out.Status): $($out.Body)"

# 4: Brevo.
if ($EmailTo) {
    $mail = Call POST "/email-test?to=$([uri]::EscapeDataString($EmailTo))"
    Report '#4 email via Brevo' ($mail.Status -eq 200) "HTTP $($mail.Status): $($mail.Body)"
} else {
    Write-Host 'SKIP  #4 email via Brevo  (pass -EmailTo you@example.com to send one)' -ForegroundColor Yellow
}

# 5: CORS for each origin.
foreach ($o in $Origin) {
    $c = Call GET '/cors' @{ Origin = $o }
    $allowed = $c.Headers['Access-Control-Allow-Origin']
    Report "#5 CORS from $o" ($c.Status -eq 200 -and $allowed -eq $o) "Access-Control-Allow-Origin=[$allowed]"
}

# 8: memory after some traffic.
1..15 | ForEach-Object { [void](Call GET '/db'); [void](Call GET '/diag') }
$diag = Call GET '/diag'
if ($diag.Status -eq 200) {
    $d = $diag.Body | ConvertFrom-Json
    Report '#8 memory (working set < 200 MB)' ($d.workingSetMb -lt 200) "working set $($d.workingSetMb) MB, private $($d.privateMemoryMb) MB, server GC=$($d.gc.isServerGc)"
    Report '#10 time-zone conversion' ($d.timeZone.nodaTime -eq $d.timeZone.expectedUtc) "NodaTime=$($d.timeZone.nodaTime), TimeZoneInfo=$($d.timeZone.timeZoneInfo)"
    Write-Host ("      runtime={0} os={1} uptime={2}s" -f $d.runtime, $d.os, $d.uptimeSeconds) -ForegroundColor DarkGray
    Write-Host ("      forwarded: scheme={0} remoteIp={1} X-Forwarded-For=[{2}] X-Forwarded-Proto=[{3}]" -f $d.forwarded.scheme, $d.forwarded.remoteIp, $d.forwarded.xForwardedFor, $d.forwarded.xForwardedProto) -ForegroundColor DarkGray
} else {
    Report '#8/#10 /diag' $false "HTTP $($diag.Status): $($diag.Body)"
}

Write-Host "`nNot covered here: #6 SignalR (open $base/signalr.html), #7 deploying from GitHub Actions, #9 idle latency (run this script again after ~30 minutes idle and compare the first /health time)." -ForegroundColor Yellow
if ($failed -gt 0) { Write-Host "$failed check(s) FAILED" -ForegroundColor Red; exit 1 }
Write-Host 'All automated checks PASSED' -ForegroundColor Green
