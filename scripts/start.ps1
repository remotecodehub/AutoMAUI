[CmdletBinding()]
param(
    [string]$Environment = "Production",
    [string]$Urls = "http://0.0.0.0:5055",
    [switch]$SkipSmtpValidation
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Write-Info {
    param([string]$Message)
    Write-Host "[INFO] $Message" -ForegroundColor Cyan
}

function Write-Success {
    param([string]$Message)
    Write-Host "[OK]   $Message" -ForegroundColor Green
}

function Write-WarningMessage {
    param([string]$Message)
    Write-Host "[WARN] $Message" -ForegroundColor Yellow
}

function Write-Failure {
    param([string]$Message)
    Write-Host "[ERROR] $Message" -ForegroundColor Red
}

function Import-EnvironmentFile {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Environment file not found: $Path"
    }

    Write-Info "Loading environment configuration..."

    foreach ($line in Get-Content -LiteralPath $Path) {
        $trimmed = $line.Trim()

        if ([string]::IsNullOrWhiteSpace($trimmed)) {
            continue
        }

        if ($trimmed.StartsWith("#")) {
            continue
        }

        if ($trimmed -notmatch '^([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)$') {
            continue
        }

        $name = $Matches[1]
        $value = $Matches[2].Trim()

        # Remove matching surrounding quotes.
        if (
            $value.Length -ge 2 -and
            (
                ($value.StartsWith('"') -and $value.EndsWith('"')) -or
                ($value.StartsWith("'") -and $value.EndsWith("'"))
            )
        ) {
            $value = $value.Substring(1, $value.Length - 2)
        }

        # Explicit process-level variables take precedence over .env.
        $existingValue = [Environment]::GetEnvironmentVariable(
            $name,
            [EnvironmentVariableTarget]::Process
        )

        if ([string]::IsNullOrEmpty($existingValue)) {
            [Environment]::SetEnvironmentVariable(
                $name,
                $value,
                [EnvironmentVariableTarget]::Process
            )
        }
    }

    Write-Success "Environment configuration loaded."
}

function Assert-EnvironmentVariable {
    param(
        [string]$Name,
        [switch]$Optional
    )

    $value = [Environment]::GetEnvironmentVariable(
        $Name,
        [EnvironmentVariableTarget]::Process
    )

    if ([string]::IsNullOrWhiteSpace($value)) {
        if ($Optional) {
            Write-WarningMessage "$Name is not configured."
            return
        }

        throw "Required environment variable '$Name' is missing."
    }

    Write-Success "$Name configured."
}

function Get-RepositoryRoot {
    $current = $PSScriptRoot

    if ([string]::IsNullOrWhiteSpace($current)) {
        throw "Unable to determine script directory."
    }

    return (Resolve-Path -LiteralPath $current).Path
}

try {
    Write-Host ""
    Write-Host "========================================" -ForegroundColor DarkCyan
    Write-Host "          AutoMAUI Server" -ForegroundColor Cyan
    Write-Host "========================================" -ForegroundColor DarkCyan
    Write-Host ""

    if ($PSVersionTable.PSVersion.Major -lt 7) {
        throw "PowerShell 7 or newer is required."
    }

    $repositoryRoot = Get-RepositoryRoot
    Set-Location -LiteralPath $repositoryRoot

    $envFile = Join-Path $repositoryRoot ".env"
    $projectFile = Join-Path `
        $repositoryRoot `
        "src/server/AutoMAUI.Server/AutoMAUI.Server.csproj"

    if (-not (Test-Path -LiteralPath $projectFile -PathType Leaf)) {
        throw "Server project not found: $projectFile"
    }

    Import-EnvironmentFile -Path $envFile

    Write-Info "Validating startup configuration..."

    Assert-EnvironmentVariable -Name "SEED_USER_EMAIL"
    Assert-EnvironmentVariable -Name "JWT_KEY"

    if (-not $SkipSmtpValidation) {
        Assert-EnvironmentVariable -Name "SMTP_USER"
        Assert-EnvironmentVariable -Name "SMTP_PASS"
        Assert-EnvironmentVariable -Name "SMTP_HOST"
        Assert-EnvironmentVariable -Name "SMTP_PORT"
    }

    $jwtKey = [Environment]::GetEnvironmentVariable("JWT_KEY")

    try {
        $decodedKey = [Convert]::FromBase64String($jwtKey)

        if ($decodedKey.Length -lt 32) {
            throw "JWT_KEY must contain at least 256 bits of entropy."
        }
    }
    catch {
        throw "JWT_KEY must be a valid Base64-encoded key with at least 256 bits."
    }

    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue

    if ($null -eq $dotnet) {
        throw ".NET SDK was not found in PATH."
    }

    Write-Info "Checking .NET SDK..."

    dotnet --version

    if ($LASTEXITCODE -ne 0) {
        throw "Unable to execute dotnet."
    }

    $env:ASPNETCORE_ENVIRONMENT = $Environment
    $env:ASPNETCORE_URLS = $Urls

    Write-Success "Startup configuration validated."

    Write-Host ""
    Write-Info "Starting AutoMAUI.Server..."
    Write-Host "Environment: $Environment" -ForegroundColor Gray
    Write-Host "Address:     $Urls" -ForegroundColor Gray
    Write-Host "Health:      $($Urls.TrimEnd('/'))/health" -ForegroundColor Gray
    Write-Host "Readiness:   $($Urls.TrimEnd('/'))/health/ready" -ForegroundColor Gray
    Write-Host ""

    # Use the repository's global.json SDK selection.
    & dotnet run `
        --no-launch-profile `
        --project $projectFile `
        --urls $Urls

    $exitCode = $LASTEXITCODE

    if ($exitCode -ne 0) {
        Write-Failure "Server exited with code $exitCode."
    }
    else {
        Write-Success "Server stopped successfully."
    }

    exit $exitCode
}
catch {
    Write-Host ""
    Write-Failure $_.Exception.Message
    exit 1
}
