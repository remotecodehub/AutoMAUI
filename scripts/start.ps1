[CmdletBinding()]
param(
    [ValidateSet("T4", "L4", "G4", "H100", "A100")]
    [string]$Gpu = "T4"
)

$ErrorActionPreference = "Stop"

# ============================================================
# Paths
# ============================================================

$ScriptDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path

$RepositoryRoot = (
    Resolve-Path (Join-Path $ScriptDirectory "..")
).Path

$BashScript = Join-Path $ScriptDirectory "start.sh"

# ============================================================
# Helpers
# ============================================================

function Write-Info {
    param([string]$Message)
    Write-Host "[AutoMAUI] $Message" -ForegroundColor Cyan
}

function Stop-WithError {
    param([string]$Message)
    Write-Host "[ERROR] $Message" -ForegroundColor Red
    exit 1
}

# ============================================================
# Validate
# ============================================================

if (-not (Test-Path $BashScript)) {
    Stop-WithError "scripts/start.sh not found."
}

if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    Stop-WithError "Windows Package Manager (winget) is required."
}

# ============================================================
# Install WSL
# ============================================================

if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) {
    Write-Info "Installing WSL..."
    winget install `
        --id Microsoft.WSL `
        --exact `
        --accept-package-agreements `
        --accept-source-agreements

}

# ============================================================
# Install Ubuntu
# ============================================================

$Distributions = & wsl.exe --list --quiet

if ($LASTEXITCODE -ne 0) {
    Write-Info "Installing Ubuntu..."
    & wsl.exe --install -d Ubuntu
    if ($LASTEXITCODE -ne 0) {
        Stop-WithError "WSL Ubuntu installation failed."
    }
    Write-Host ""
    Write-Host "Ubuntu was installed."
    Write-Host "Complete its first-run user creation, then execute this script again."
    exit 0
}

if (-not ($Distributions -match "Ubuntu")) {
    Write-Info "Installing Ubuntu distribution..."
    & wsl.exe --install -d Ubuntu
    if ($LASTEXITCODE -ne 0) {
        Stop-WithError "Ubuntu installation failed."
    }
    Write-Host ""
    Write-Host "Complete Ubuntu first-run configuration and execute again."
    exit 0
}

# ============================================================
# Convert Windows path to WSL path
# ============================================================

$Drive = ([System.IO.Path]::GetPathRoot($RepositoryRoot)).
    TrimEnd('\').
    TrimEnd(':').
    ToLowerInvariant()

$RelativePath = $RepositoryRoot.Substring(
    [System.IO.Path]::GetPathRoot($RepositoryRoot).Length
).Replace('\', '/')

$WslRepository = "/mnt/$Drive/$RelativePath"
$WslScript = "$WslRepository/scripts/start.sh"

# ============================================================
# Execute
# ============================================================

Write-Info "Starting AutoMAUI Colab workflow."
Write-Info "GPU: $Gpu"
Write-Info "Repository: $WslRepository"

$Command = @"
chmod +x '$WslScript' &&
AUTOMAI_COLAB_GPU='$Gpu' bash '$WslScript'
"@

& wsl.exe bash -lc $Command

if ($LASTEXITCODE -ne 0) {
    Stop-WithError "AutoMAUI startup failed with exit code $LASTEXITCODE."
}