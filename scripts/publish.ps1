<#
.SYNOPSIS
  Publishes the API for IIS (MonsterASP.NET) and zips it for manual upload.

.DESCRIPTION
  Produces a win-x64, framework-dependent, ReadyToRun package in ./publish and ./mawid-api-win-x64.zip.
  appsettings.Development.json is never included. The package contains no secrets and no production settings: set them as
  environment variables in the host's panel (see README, "Production settings"). The deploy-backend workflow is the normal
  way to deploy; this script is the manual fallback.

.EXAMPLE
  ./scripts/publish.ps1
#>
[CmdletBinding()]
param(
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot -Parent) 'publish'),
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'backend/src/Mawid.Api/Mawid.Api.csproj'
$zip = Join-Path $root 'mawid-api-win-x64.zip'

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

dotnet publish $project -c $Configuration -r win-x64 --self-contained false -p:PublishReadyToRun=true -o $Output
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

if (Test-Path (Join-Path $Output 'appsettings.Production.json')) {
    Remove-Item (Join-Path $Output 'appsettings.Production.json') -Force
    Write-Warning 'Removed a local appsettings.Production.json from the package (secrets must not be zipped by accident).'
}

Compress-Archive -Path (Join-Path $Output '*') -DestinationPath $zip -CompressionLevel Optimal
$sizeMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Package ready: $zip ($sizeMb MB)" -ForegroundColor Green
Write-Host "Next: upload it to the host and set the production settings as environment variables in the host's panel."
