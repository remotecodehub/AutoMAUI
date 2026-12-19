#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Starts AutoMAUI.Server on Windows PowerShell 7+ using configuration loaded from the repository root .env file.
.DESCRIPTION
    Loads environment variables from .env without printing secret values, validates required startup configuration
    (SEED_USER_EMAIL, JWT_KEY, and SMTP settings when bootstrap delivery is enabled), preserves existing process
    environment variables and the repository's configured SQLite connection string, verifies the .NET SDK, and
    launches AutoMAUI.Server with clean Ctrl+C shutdown and exit-code propagation.
#>
[CmdletBinding()]
param(
    [string]$Urls = $env:ASPNETCORE_URLS,
    [string]$Environment = $env:ASPNETCORE_ENVIRONMENT
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = $PSScriptRoot
$envFile = Join-Path $repoRoot '.env'
$serverProject = Join-Path $repoRoot 'src/server/AutoMAUI.Server/AutoMAUI.Server.csproj'

if (-not (Test-Path $serverProject)) {
    Write-Error "AutoMAUI.Server project was not found at '$serverProject'."
    exit 1
}

# 1. Load .env preserving already-set process environment variables.
if (Test-Path $envFile) {
    $loadedCount = 0
    foreach ($rawLine in Get-Content -Path $envFile -Encoding UTF8) {
        $line = $rawLine.Trim()
        if ([string]::IsNullOrWhiteSpace($line) -or $line.StartsWith('#')) {
            continue
        }

        $eqIndex = $line.IndexOf('=')
        if ($eqIndex -le 0) {
            continue
        }

        $name = $line.Substring(0, $eqIndex).Trim()
        $value = $line.Substring($eqIndex + 1).Trim()

        if (($value.StartsWith('"') -and $value.EndsWith('"') -and $value.Length -ge 2) -or
            ($value.StartsWith("'") -and $value.EndsWith("'") -and $value.Length -ge 2)) {
            $value = $value.Substring(1, $value.Length - 2)
        }

        # Never overwrite an environment variable explicitly supplied by the caller process.
        $existing = [Environment]::GetEnvironmentVariable($name, 'Process')
        if ([string]::IsNullOrEmpty($existing)) {
            [Environment]::SetEnvironmentVariable($name, $value, 'Process')
            $loadedCount++
        }
    }

    Write-Host "[AutoMAUI] Loaded $loadedCount environment variable(s) from .env (existing process values preserved; secret values redacted)." -ForegroundColor Cyan
}
else {
    Write-Warning "[AutoMAUI] Root .env file not found at '$envFile'. Relying on existing process environment variables."
}

# 2. Validate required startup configuration (without printing secret values).
$missing = [System.Collections.Generic.List[string]]::new()

if ([string]::IsNullOrWhiteSpace($env:SEED_USER_EMAIL)) {
    $missing.Add('SEED_USER_EMAIL')
}

if ([string]::IsNullOrWhiteSpace($env:JWT_KEY)) {
    $missing.Add('JWT_KEY')
}

$smtpHost = $env:SMTP_HOST
$smtpPort = $env:SMTP_PORT
$smtpUser = $env:SMTP_USER
$smtpPass = $env:SMTP_PASS
if ([string]::IsNullOrWhiteSpace($smtpHost) -or
    [string]::IsNullOrWhiteSpace($smtpPort) -or
    [string]::IsNullOrWhiteSpace($smtpUser) -or
    [string]::IsNullOrWhiteSpace($smtpPass)) {
    Write-Warning "[AutoMAUI] SMTP settings (SMTP_HOST, SMTP_PORT, SMTP_USER, SMTP_PASS) are incomplete. First-run bootstrap email delivery requires complete SMTP settings."
}

if ($missing.Count -gt 0) {
    Write-Error "[AutoMAUI] Missing required environment variable(s): $($missing -join ', '). Configure them in .env or the current shell."
    exit 1
}

# 3. Verify .NET SDK availability.
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if ($null -eq $dotnetCmd) {
    Write-Error "[AutoMAUI] The .NET SDK ('dotnet') is not installed or not on PATH."
    exit 1
}

$sdkVersion = (& dotnet --version).Trim()
Write-Host "[AutoMAUI] Detected .NET SDK: $sdkVersion" -ForegroundColor Cyan

# 4. Bind API address without overwriting SQLite connection string.
if ([string]::IsNullOrWhiteSpace($Urls)) {
    $Urls = 'http://localhost:5055'
}

if (-not [string]::IsNullOrWhiteSpace($Environment)) {
    $env:ASPNETCORE_ENVIRONMENT = $Environment
}

$primaryUrl = ($Urls -split ';')[0].TrimEnd('/')
Write-Host "[AutoMAUI] Starting AutoMAUI.Server..." -ForegroundColor Green
Write-Host "  API Base URL : $primaryUrl" -ForegroundColor White
Write-Host "  Health Live  : $primaryUrl/health/live" -ForegroundColor White
Write-Host "  Health Ready : $primaryUrl/health/ready" -ForegroundColor White
Write-Host "  Health Full  : $primaryUrl/health" -ForegroundColor White
Write-Host "  Press Ctrl+C to stop cleanly." -ForegroundColor DarkGray

# 5. Launch AutoMAUI.Server and propagate its exact exit code.
& dotnet run --project $serverProject --no-launch-profile --urls $Urls
exit $LASTEXITCODE
