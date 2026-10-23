<#
.SYNOPSIS
  End-to-end smoke test of a running Mawid API: register -> business -> service -> staff -> hours ->
  availability -> book -> replay -> conflict -> view -> cancel -> rebook -> owner list.

.DESCRIPTION
  Prints PASS/FAIL per step and exits non-zero if any step fails. Works on Windows PowerShell 5.1 and PowerShell 7.
  It creates a throwaway owner and business with random names; it does not delete them afterwards.
  Guest booking/cancel calls are limited to 10 per 10 minutes per IP and one run uses 5, so wait about 10 minutes
  between runs against the same server.

.PARAMETER ApiBaseUrl
  Base URL of the API. Defaults to $env:API_BASE_URL, then http://localhost:8080.

.EXAMPLE
  ./scripts/smoke.ps1 -ApiBaseUrl http://localhost:8080
#>
[CmdletBinding()]
param(
    [string]$ApiBaseUrl = $(if ($env:API_BASE_URL) { $env:API_BASE_URL } else { 'http://localhost:8080' })
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$base = $ApiBaseUrl.TrimEnd('/')
$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromSeconds(120)   # the first request after idle can take ~30 s on a free host
$script:failures = 0
$script:token = $null

function Invoke-Api {
    param([string]$Method, [string]$Path, $Body = $null, [hashtable]$Headers = @{}, [switch]$Anonymous)
    $request = New-Object System.Net.Http.HttpRequestMessage ([System.Net.Http.HttpMethod]::new($Method), "$base$Path")
    if ($null -ne $Body) {
        $json = if ($Body -is [string]) { $Body } else { $Body | ConvertTo-Json -Depth 10 -Compress }
        $request.Content = New-Object System.Net.Http.StringContent ($json, [Text.Encoding]::UTF8, 'application/json')
    }
    if ($script:token -and -not $Anonymous) {
        $request.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue ('Bearer', $script:token)
    }
    foreach ($key in $Headers.Keys) { [void]$request.Headers.TryAddWithoutValidation($key, [string]$Headers[$key]) }
    $response = $http.SendAsync($request).Result
    $text = $response.Content.ReadAsStringAsync().Result
    $parsed = $null
    if ($text) { try { $parsed = $text | ConvertFrom-Json } catch { $parsed = $null } }
    $replayed = $null
    $values = $null
    if ($response.Headers.TryGetValues('Idempotent-Replayed', [ref]$values)) { $replayed = ($values | Select-Object -First 1) }
    [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $parsed; Raw = $text; Replayed = $replayed }
}

function Step {
    param([string]$Name, [scriptblock]$Action)
    try {
        $detail = & $Action
        Write-Host ("PASS  {0}{1}" -f $Name, $(if ($detail) { "  ($detail)" } else { '' })) -ForegroundColor Green
    } catch {
        $script:failures++
        Write-Host ("FAIL  {0}  -> {1}" -f $Name, $_.Exception.Message) -ForegroundColor Red
    }
}

function Expect($Condition, [string]$Message) { if (-not $Condition) { throw $Message } }

function Expect-Status($Response, [int]$Status, [string]$Code = $null) {
    if ($Response.Status -ne $Status) { throw "expected HTTP $Status but got $($Response.Status): $($Response.Raw)" }
    if ($Code -and $Response.Body.code -ne $Code) { throw "expected code '$Code' but got '$($Response.Body.code)'" }
}

$suffix = -join ((48..57) + (97..122) | Get-Random -Count 8 | ForEach-Object { [char]$_ })
$email = "smoke-$suffix@example.com"
$slug = "smoke-$suffix"
$ctx = @{}

Write-Host "Smoke test against $base" -ForegroundColor Cyan

Step 'health answers without a database' {
    $r = Invoke-Api GET '/health' -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.status -eq 'ok') 'status is not ok'
}

Step 'register an owner' {
    $r = Invoke-Api POST '/api/v1/auth/register' @{ email = $email; password = 'Smoke-Pass1'; fullName = 'Smoke Owner' } -Anonymous
    Expect-Status $r 201
    $script:token = $r.Body.accessToken
    $ctx.refreshToken = $r.Body.refreshToken
    Expect ($script:token) 'no access token returned'
}

Step 'create the business' {
    $r = Invoke-Api POST '/api/v1/owner/business' @{ name = 'Smoke Salon'; slug = $slug; phone = '+201000000000'; address = '1 Smoke St' }
    Expect-Status $r 201
    "slug $slug, zone $($r.Body.timeZoneId)"
}

Step 'add a 30-minute service' {
    $r = Invoke-Api POST '/api/v1/owner/services' @{ name = 'Haircut'; durationMinutes = 30; price = 150 }
    Expect-Status $r 201
    $ctx.serviceId = $r.Body.id
}

Step 'add a staff member' {
    $r = Invoke-Api POST '/api/v1/owner/staff' @{ name = 'Ahmed' }
    Expect-Status $r 201
    $ctx.staffId = $r.Body.id
}

Step 'assign the service to the staff member' {
    $r = Invoke-Api PUT "/api/v1/owner/staff/$($ctx.staffId)/services" @{ serviceIds = @($ctx.serviceId) }
    Expect-Status $r 200
}

Step 'set working hours (every day 10-14 and 15-20)' {
    $intervals = @()
    foreach ($day in 0..6) {
        $intervals += @{ dayOfWeek = $day; start = '10:00'; end = '14:00' }
        $intervals += @{ dayOfWeek = $day; start = '15:00'; end = '20:00' }
    }
    $r = Invoke-Api PUT "/api/v1/owner/staff/$($ctx.staffId)/working-hours" @{ intervals = $intervals }
    Expect-Status $r 200
    Expect ($r.Body.intervals.Count -eq 14) "expected 14 intervals, got $($r.Body.intervals.Count)"
}

Step 'the public page lists the service and staff' {
    $r = Invoke-Api GET "/api/v1/public/businesses/$slug" -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.services.Count -eq 1 -and $r.Body.staff.Count -eq 1) 'service or staff missing on the public page'
}

Step 'availability shows days with free slots' {
    $from = (Get-Date).AddDays(1).ToString('yyyy-MM-dd')
    $to = (Get-Date).AddDays(8).ToString('yyyy-MM-dd')
    $r = Invoke-Api GET "/api/v1/public/businesses/$slug/availability/days?serviceId=$($ctx.serviceId)&from=$from&to=$to" -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.days.Count -gt 0) 'no available days'
    $ctx.date = $r.Body.days[0].date
    "first day $($ctx.date), $($r.Body.days[0].slotCount) slots"
}

Step 'availability lists times for that day' {
    $r = Invoke-Api GET "/api/v1/public/businesses/$slug/availability/slots?serviceId=$($ctx.serviceId)&date=$($ctx.date)" -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.slots.Count -gt 0) 'no slots'
    $ctx.start = $r.Body.slots[0].startUtc
    "first slot $($r.Body.slots[0].localTime) ($($r.Body.timeZoneId))"
}

$bookingBody = { @{ serviceId = $ctx.serviceId; startUtc = $ctx.start; customer = @{ name = 'Smoke Guest'; phone = '01012345678'; email = 'guest@example.com' }; language = 'en' } }
$key = "smoke-$suffix"

Step 'book the first slot (201)' {
    $r = Invoke-Api POST "/api/v1/public/businesses/$slug/appointments" (& $bookingBody) @{ 'Idempotency-Key' = $key } -Anonymous
    Expect-Status $r 201
    $ctx.appointmentId = $r.Body.id
    $ctx.manageToken = $r.Body.manageToken
    "appointment $($ctx.appointmentId), staff $($r.Body.staff.name)"
}

Step 'replaying the same Idempotency-Key returns the same booking (200)' {
    $r = Invoke-Api POST "/api/v1/public/businesses/$slug/appointments" (& $bookingBody) @{ 'Idempotency-Key' = $key } -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.id -eq $ctx.appointmentId) 'replay returned a different appointment'
    Expect ($r.Replayed -eq 'true') 'Idempotent-Replayed header missing'
}

Step 'a second customer cannot take the same time (409 slot_taken)' {
    $other = @{ serviceId = $ctx.serviceId; startUtc = $ctx.start; customer = @{ name = 'Other Guest'; phone = '01099999999'; email = 'other@example.com' } }
    $r = Invoke-Api POST "/api/v1/public/businesses/$slug/appointments" $other -Anonymous
    Expect-Status $r 409 'slot_taken'
}

Step 'a wrong manage token is rejected (403 invalid_token)' {
    $r = Invoke-Api GET "/api/v1/public/appointments/$($ctx.appointmentId)" -Headers @{ 'X-Manage-Token' = 'wrong' } -Anonymous
    Expect-Status $r 403 'invalid_token'
}

Step 'the guest views the appointment with the manage token' {
    $r = Invoke-Api GET "/api/v1/public/appointments/$($ctx.appointmentId)" -Headers @{ 'X-Manage-Token' = $ctx.manageToken } -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.canCancel -eq $true) 'canCancel should be true'
}

Step 'the owner sees the booking' {
    $r = Invoke-Api GET "/api/v1/owner/appointments?from=$($ctx.date)&to=$($ctx.date)"
    Expect-Status $r 200
    Expect ($r.Body.totalCount -ge 1) 'owner list is empty'
}

Step 'the guest cancels (200)' {
    $r = Invoke-Api POST "/api/v1/public/appointments/$($ctx.appointmentId)/cancel" '{}' @{ 'X-Manage-Token' = $ctx.manageToken } -Anonymous
    Expect-Status $r 200
    Expect ($r.Body.status -eq 'CancelledByCustomer') "unexpected status $($r.Body.status)"
}

Step 'the freed time can be booked again' {
    $again = @{ serviceId = $ctx.serviceId; startUtc = $ctx.start; customer = @{ name = 'Second Guest'; phone = '01011112222'; email = 'second@example.com' } }
    $r = Invoke-Api POST "/api/v1/public/businesses/$slug/appointments" $again -Anonymous
    Expect-Status $r 201
}

Step 'refresh rotates the token and logout revokes it' {
    $r = Invoke-Api POST '/api/v1/auth/refresh' @{ refreshToken = $ctx.refreshToken } -Anonymous
    Expect-Status $r 200
    $next = $r.Body.refreshToken
    Expect-Status (Invoke-Api POST '/api/v1/auth/logout' @{ refreshToken = $next } -Anonymous) 204
    Expect-Status (Invoke-Api POST '/api/v1/auth/refresh' @{ refreshToken = $next } -Anonymous) 401 'refresh_token_invalid'
}

$http.Dispose()
Write-Host ''
if ($script:failures -gt 0) {
    Write-Host "$script:failures step(s) FAILED" -ForegroundColor Red
    exit 1
}
Write-Host 'All steps PASSED' -ForegroundColor Green
exit 0
