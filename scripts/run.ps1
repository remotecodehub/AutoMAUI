param()

$ErrorActionPreference = "Stop"

# Resolve repository paths independently of the current working directory.
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$Dockerfile = Join-Path $ProjectRoot "docker/Dockerfile"
$EnvFile = Join-Path $ProjectRoot ".env"

# Docker configuration.
$ImageName = "automaui-server:local"
$ContainerName = "automaui-api"

# Parse supported switches.
$BuildRequested = $false
$StopRequested = $false
$LogsRequested = $false
$DesktopRequested = $false
$RemoveRequested = $false

foreach ($argument in $args) {
    switch ($argument.ToLowerInvariant()) {
        "-b"      	{ $BuildRequested = $true }
        "--build" 	{ $BuildRequested = $true }
        "-build"  	{ $BuildRequested = $true }
	"-s"      	{ $StopRequested = $true }
	"--stop"  	{ $StopRequested = $true }
	"-stop"   	{ $StopRequested = $true }
	"-l"      	{ $LogsRequested = $true }
	"--logs"  	{ $LogsRequested = $true }
	"-logs"   	{ $LogsRequested = $true }
	"-d"     	{ $DesktopRequested = $true }
	"--desktop"  	{ $DesktopRequested = $true }
	"-desk"   	{ $DesktopRequested = $true }
	"-r"     	{ $RemoveRequested = $true }
	"--rm"     	{ $RemoveRequested = $true }
	"--remove"  	{ $RemoveRequested = $true }


        default {
            throw "Unknown argument: $argument. Supported arguments: -b, --build, -s, --stop, -l, --logs"
        }
    }
}



function Invoke-Docker {
    param(
        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    & docker @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "Docker command failed with exit code $LASTEXITCODE."
    }
}


function Invoke-Dotnet {
    param(
	[Parameter(Mandatory)]
	[string[]]$Arguments
    )

    & dotnet @Arguments
    
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed with exit code $LASTEXITCODE."
    }
}

function Remove-Container { 
    # Remove the previous container, if present.
    & docker container inspect $ContainerName *> $null

    if ($LASTEXITCODE -eq 0) {
        Write-Host "Removing previous container..." -ForegroundColor Yellow
        Invoke-Docker -Arguments @("rm", "-f", $ContainerName)
    }
}

function Start-Container {

    # Start the API container.
    Write-Host ""
    Write-Host "Starting $ContainerName..." -ForegroundColor Cyan

    Invoke-Docker -Arguments @(
        "run",
        "-d",
        "--name", $ContainerName,
        "--restart", "unless-stopped",
        "--env-file", $EnvFile,
        "-e", "AUTOMAI_CONTAINER_ROLE=api",
        "-e", "AUTOMAI_SERVER_HOST=0.0.0.0",
        "-e", "AUTOMAI_SERVER_PORT=8080",
        "-e", "Database__ConnectionString=Data Source=/data/automaui.db;Cache=Shared;Foreign Keys=True;",
        "-p", "5055:8080",
        "-v", "automaui-data:/data",
        "-v", "automaui-models:/models",
        $ImageName
    )

    Write-Host ""
    Write-Host "AutoMAUI API started successfully." -ForegroundColor Green
    Write-Host "Container: $ContainerName"
    Write-Host "Image:     $ImageName"
    Write-Host "API:       http://localhost:5055"
    Write-Host "Network:   http://192.168.3.2:5055"
    Write-Host ""
    Write-Host "Useful commands:" -ForegroundColor Cyan
    Write-Host "  docker logs -f $ContainerName"
    Write-Host "  docker ps --filter name=$ContainerName"
    Write-Host "  docker stop $ContainerName"

}

function Start-Desktop {
    Write-Host ""
    Write-Host "Starting Desktop client..." -ForegroundColor Cyan
	
    Push-Location $ProjectRoot
    Invoke-Dotnet -Arguments @(
	"run",
	"--project",
	".\src\client\AutoMAUI.Client",
	"--framework",
	"net11.0-windows10.0.19041.0"
    )
    Pop-Location
}

# Validate required files.
if (-not (Test-Path $Dockerfile)) {
    throw "Dockerfile not found: $Dockerfile"
}

if (-not (Test-Path $EnvFile)) {
    throw ".env not found: $EnvFile"
}

# Check whether the local image exists.
& docker image inspect $ImageName *> $null
$ImageExists = ($LASTEXITCODE -eq 0)

# Build when explicitly requested or when no local image exists.
if ($BuildRequested -or -not $ImageExists) {
    Write-Host ""
    Write-Host "Building $ImageName (no cache)..." -ForegroundColor Cyan

    Invoke-Docker -Arguments @(
        "build",
        "--no-cache",
        "-f", $Dockerfile,
        "-t", $ImageName,
        $ProjectRoot
    )

    Write-Host "Image build completed." -ForegroundColor Green

    Remove-Container
    Start-Container    
    
    if ($DesktopRequested) {
	Start-Desktop
    } 	
    
    exit 0
} 

if ($LogsRequested) {
    Invoke-Docker -Arguments @(
	"logs",
	 "-f", $ContainerName
    )
    exit 0
} 

if ($StopRequested) {
    Invoke-Docker -Arguments @(
	"stop",
	$ContainerName
    )
    exit 0
}

if ($DesktopRequested) {
    Start-Desktop
    exit 0	
}

if ($RemoveRequested) {
    Invoke-Docker -Arguments @(
	"rm",
	$ContainerName
    )
    exit 0
}

Write-Host "Using existing local image: $ImageName" -ForegroundColor Cyan
Remove-Container
Start-Container
Start-Desktop
