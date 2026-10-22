[CmdletBinding()]
param(
    [Parameter(Mandatory=$false)][Alias("c")][string]$Configuration = "Release"
    )
    
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$ErrorActionPreference = "Stop"
function Get-Report {
    $resultsDir = Resolve-Path (Join-Path $repoRoot "TestResults")
    $reportDir = Join-Path $resultsDir 'Report'
    $coverageFiles = @(Get-ChildItem -Path $resultsDir -Filter 'coverage.cobertura*.xml' -File -Recurse -ErrorAction SilentlyContinue)

    if ($coverageFiles.Count -eq 0) {
        "## Coverage report`n`nReportGenerator was not run because no Cobertura coverage XML was produced by the test run." | Add-Content -Path $env:GITHUB_STEP_SUMMARY
        Write-Warning "No coverage.cobertura*.xml files found under $resultsDir."
        exit 1
    }

    $reports = ($coverageFiles | ForEach-Object { $_.FullName }) -join ';'

    New-Item -ItemType Directory -Force -Path $reportDir | Out-Null

    dotnet tool run reportgenerator "-reports:$reports" "-targetdir:$reportDir" '-reporttypes:MarkdownSummary;TextSummary' '-classfilters:+AutoCore*;+AutoSerialization*;'

    if ($LASTEXITCODE -ne 0) { 
        Write-Error "ReportGenerator failed with exit code $LASTEXITCODE."; 
        exit $LASTEXITCODE 
    }
    
    foreach ($name in @('Summary.md', 'Summary.txt')) {
        $reportPath = Join-Path $reportDir $name
        if (-not (Test-Path $reportPath)) { throw "Expected ReportGenerator output was not produced: $reportPath" }
        Write-Host "Generated report: $reportPath"
    }
}

Push-Location $repoRoot

try {
    
    Write-Host "==> Restoring tools..." -ForegroundColor Cyan
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet tool restore failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }
    
    Write-Host "==> Restoring solution..." -ForegroundColor Cyan
    dotnet restore AutoMAUI.slnx
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet restore failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host "==> Building solution ($Configuration)..." -ForegroundColor Cyan
    dotnet build AutoMAUI.slnx --configuration $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet build failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host "==> Running automated tests ($Configuration)..." -ForegroundColor Cyan
    dotnet test ./tests/AutoSerialization.Tests/AutoSerialization.Tests.csproj --configuration $Configuration --no-build --verbosity normal --report-trx --report-trx-filename test-results.trx --coverlet --coverlet-output-format cobertura
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet test failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host "==> Generating summary for tests run ($Configuration)..." -ForegroundColor Cyan
    Get-Report

    Write-Host "==> Build and tests completed successfully!" -ForegroundColor Green
}
finally {
    Pop-Location
}

