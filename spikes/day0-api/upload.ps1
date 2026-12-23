<#
.SYNOPSIS
  Uploads spikes/day0-api/publish to the website's wwwroot over FTP with TLS, using curl.exe (built into Windows).
  The password is typed into the terminal, sent to curl through stdin, and never stored.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\spikes\day0-api\upload.ps1
#>
[CmdletBinding()]
param(
    [string]$FtpHost = 'site101622.siteasp.net',
    [string]$User = 'site101622',
    [string]$RemoteRoot = 'wwwroot',
    [string]$Source = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Source) {
    $here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
    $Source = Join-Path $here 'publish'
}

if (-not (Test-Path (Join-Path $Source 'Day0Api.dll'))) {
    Write-Host "Nothing to upload: $Source has no Day0Api.dll. Run the 'dotnet publish' step first." -ForegroundColor Red
    exit 1
}

$secure = Read-Host "FTP password for $User (typing is hidden)" -AsSecureString
$password = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))

function Send-File([string]$LocalPath, [string]$RemotePath, [bool]$Tls) {
    # Credentials go through a curl config on stdin so they never appear in the process list.
    $config = "user = `"$User`:$password`"`n"
    $args = @('--silent', '--show-error', '--fail', '--ftp-create-dirs', '--ftp-pasv', '--connect-timeout', '30', '--max-time', '300', '-K', '-', '-T', $LocalPath, "ftp://$FtpHost/$RemotePath")
    if ($Tls) { $args = @('--ssl-reqd', '--ssl-no-revoke', '--tlsv1.2', '--tls-max', '1.2') + $args }
    $output = $config | & curl.exe @args 2>&1
    if ($LASTEXITCODE -ne 0) { throw "curl exit $LASTEXITCODE for ${RemotePath}: $output" }
}

$root = (Resolve-Path $Source).Path
$files = @(Get-ChildItem $root -Recurse -File)

# Probe with the first file: TLS first, plain FTP only if you allow it.
$tls = $true
$first = $files[0]
$firstRemote = "$RemoteRoot/" + (($first.FullName.Substring($root.Length).TrimStart('\')) -replace '\\', '/')
try { Send-File $first.FullName $firstRemote $true }
catch {
    Write-Host "FTP over TLS failed: $($_.Exception.Message)" -ForegroundColor Yellow
    $answer = Read-Host 'Try plain FTP instead? The password travels unencrypted. Type yes to continue'
    if ($answer -ne 'yes') { exit 1 }
    $tls = $false
    Send-File $first.FullName $firstRemote $false
}
Write-Host ("Connected ({0}). Uploading {1} files..." -f $(if ($tls) { 'TLS' } else { 'plain FTP' }), $files.Count) -ForegroundColor Green

# app_offline.htm makes IIS stop the app, which releases the lock on Day0Api.dll (otherwise FTP answers 550).
$offline = Join-Path ([IO.Path]::GetTempPath()) 'app_offline.htm'
Set-Content -Path $offline -Value '<html><body>Updating, back in a minute.</body></html>' -Encoding UTF8
Send-File $offline "$RemoteRoot/app_offline.htm" $tls
Write-Host 'Site taken offline for the upload (app_offline.htm).' -ForegroundColor Yellow
Start-Sleep -Seconds 5

$i = 1
foreach ($file in $files | Select-Object -Skip 1) {
    $relative = ($file.FullName.Substring($root.Length).TrimStart('\')) -replace '\\', '/'
    Send-File $file.FullName "$RemoteRoot/$relative" $tls
    $i++
    Write-Progress -Activity 'Uploading' -Status "$i / $($files.Count)  $relative" -PercentComplete (100 * $i / $files.Count)
}
Write-Progress -Activity 'Uploading' -Completed

# Bring the site back: delete app_offline.htm (curl sends the DELE command).
$deleteConfig = "user = `"$User`:$password`"`n"
$deleteArgs = @('--silent', '--show-error', '--ftp-pasv', '-K', '-', '-Q', "DELE $RemoteRoot/app_offline.htm", "ftp://$FtpHost/")
if ($tls) { $deleteArgs = @('--ssl-reqd', '--ssl-no-revoke', '--tlsv1.2', '--tls-max', '1.2') + $deleteArgs }
$null = $deleteConfig | & curl.exe @deleteArgs 2>&1
Remove-Item $offline -ErrorAction SilentlyContinue
Write-Host "Uploaded $i files to /$RemoteRoot." -ForegroundColor Green
Write-Host 'Now open https://mawid-day0.runasp.net/health  (it must say: ok)' -ForegroundColor Cyan
