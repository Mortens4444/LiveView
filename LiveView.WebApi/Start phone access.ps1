<#
.SYNOPSIS
Starts LiveView.WebApi so that the cameras can be watched and moved from a phone: https://<address of this computer>:<Port>/mobile/

.DESCRIPTION
- The cipher keys come from the configuration file of LiveView: without the same keys nobody can log in. They are only set in this
  PowerShell session, nothing is written to a file. A key that is already set as an environment variable is not changed.
- The key of the logins (JwtSigningKey) is random when it is not set: after a restart everybody has to log in again.
- HTTPS uses the development certificate of .NET. It is not issued for this computer's address, so the phone shows a warning once.
#>
param(
    # App.config of the repository, or LiveView.dll.config of an installed LiveView.
    [string]$LiveViewConfig = (Join-Path $PSScriptRoot '..\App.config'),
    [int]$Port = 7125
)

$ErrorActionPreference = 'Stop'

$settings = ([xml](Get-Content -LiteralPath $LiveViewConfig -Raw)).configuration.appSettings.add
foreach ($setting in $settings | Where-Object { $_.key -match 'Cryptor(Key|IV)$' -and $_.value }) {
    if (-not [Environment]::GetEnvironmentVariable($setting.key)) {
        [Environment]::SetEnvironmentVariable($setting.key, $setting.value)
    }
}

if (-not $env:UserPasswordCryptorKey) {
    throw "There is no UserPasswordCryptorKey in $LiveViewConfig. Give the configuration file of LiveView in -LiveViewConfig."
}

if (-not $env:JwtSigningKey) {
    $bytes = New-Object byte[] 48
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    $env:JwtSigningKey = [Convert]::ToBase64String($bytes)
}

dotnet dev-certs https | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw 'The HTTPS development certificate cannot be created (dotnet dev-certs https).'
}

$env:ASPNETCORE_URLS = "https://0.0.0.0:$Port"

Write-Host 'Open one of these on the phone (on the same network, or through a VPN):' -ForegroundColor Green
[Net.Dns]::GetHostAddresses([Net.Dns]::GetHostName()) |
    Where-Object { $_.AddressFamily -eq 'InterNetwork' -and -not [Net.IPAddress]::IsLoopback($_) } |
    ForEach-Object { Write-Host "  https://${_}:$Port/mobile/" }
Write-Host 'If the phone cannot reach it, let the port in once, as administrator:'
Write-Host "  New-NetFirewallRule -DisplayName 'LiveView phone access' -Direction Inbound -Protocol TCP -LocalPort $Port -Profile Private -Action Allow"
Write-Host 'Stop: Ctrl+C'

dotnet run --project (Join-Path $PSScriptRoot 'LiveView.WebApi.csproj') --configuration Release --no-launch-profile
exit $LASTEXITCODE
