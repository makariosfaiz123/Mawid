<#
.SYNOPSIS
  Writes the NON-SECRET production settings (appsettings.Production.json) into a publish folder.

.DESCRIPTION
  Used by the deploy-backend workflow. Never add a secret here: the connection string, Jwt__Key,
  Security__ManageTokenKey, Jobs__Key and Gmail__* belong in the host's environment variables, which override this file.
  The demo owner's login is public on purpose (documented in the README).

.EXAMPLE
  ./scripts/write-production-settings.ps1 -Path publish/appsettings.Production.json -SiteUrl https://mawid-day0.runasp.net
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Path,
    [Parameter(Mandatory)] [string]$SiteUrl,
    [string]$WebOrigin
)

$ErrorActionPreference = 'Stop'

# Until the frontend exists, email links fall back to the API's own address and only local development may call it.
$web = if ($WebOrigin) { $WebOrigin.TrimEnd('/') } else { $SiteUrl.TrimEnd('/') }
$origin = if ($WebOrigin) { $web } else { 'http://localhost:3000' }

$settings = [ordered]@{
    App      = @{ PublicWebBaseUrl = $web }
    Cors     = @{ AllowedOrigins = @($origin) }
    Email    = @{ Provider = 'Gmail' }
    Features = [ordered]@{ RunMigrationsOnStartup = $true; SeedDemoData = $true; ExposeApiDocs = $true }
    Seed     = [ordered]@{ DemoOwnerEmail = 'demo@mawid.app'; DemoOwnerPassword = 'Demo@12345' }
}

$settings | ConvertTo-Json -Depth 5 | Out-File -FilePath $Path -Encoding utf8
Write-Host "Wrote $Path (web: $web, CORS: $origin)"
