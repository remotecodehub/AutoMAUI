[CmdletBinding()]
param(
    [Parameter(Mandatory=$false)][Alias("c")][string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$resultsDir = Join-Path $repoRoot "TestResults"
$reportDir = Join-Path $resultsDir "Report"

Push-Location $repoRoot

try {
    # 1. Clean previous results if present
    if (Test-Path $resultsDir) {
        Remove-Item -Recurse -Force $resultsDir
    }

    # 2. Restore .NET local tools
    Write-Host "==> Restoring tools..." -ForegroundColor Cyan
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet tool restore failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 3. Restore solution dependencies
    Write-Host "==> Restoring solution..." -ForegroundColor Cyan
    dotnet restore AutoMAUI.slnx
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet restore failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 4. Build solution
    Write-Host "==> Building solution ($Configuration)..." -ForegroundColor Cyan
    dotnet build AutoMAUI.slnx --configuration $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet build failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 5. Run tests with TRX and Cobertura coverage
    Write-Host "==> Running automated tests ($Configuration)..." -ForegroundColor Cyan
    $testExitCode = 0
    dotnet test AutoMAUI.slnx --configuration $Configuration --no-build --verbosity normal --report-trx --report-trx-filename test-results.trx --coverlet --coverlet-output-format cobertura
    if ($LASTEXITCODE -ne 0) {
        $testExitCode = $LASTEXITCODE
    }

    # 6. Verify required artifacts
    $trxFiles = @(Get-ChildItem -Path $resultsDir -Filter "*.trx" -File -Recurse -ErrorAction SilentlyContinue)
    if ($trxFiles.Count -eq 0) {
        Write-Error "Mandatory test report (TRX) was not generated under $resultsDir."
        exit 1
    }

    $coverageFiles = @(Get-ChildItem -Path $resultsDir -Filter "coverage.cobertura*.xml" -File -Recurse -ErrorAction SilentlyContinue)
    if ($coverageFiles.Count -eq 0) {
        Write-Error "Mandatory coverage report (coverage.cobertura*.xml) was not generated under $resultsDir."
        exit 1
    }

    # 7. Generate aggregated coverage report
    Write-Host "==> Generating aggregated coverage report..." -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path $reportDir | Out-Null
    $reportsArg = ($coverageFiles | ForEach-Object { $_.FullName }) -join ';'
    dotnet tool run reportgenerator "-reports:$reportsArg" "-targetdir:$reportDir" "-reporttypes:MarkdownSummary;TextSummary" "-classfilters:+AutoCore*;+AutoSerialization*;+AutoPackages.Abstractions*;"
    if ($LASTEXITCODE -ne 0) {
        Write-Error "ReportGenerator failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 8. Package public SDK and build/pack sample service
    Write-Host "==> Packaging SDK and validating sample service..." -ForegroundColor Cyan
    $pkgDir = Join-Path $resultsDir "Packages"
    New-Item -ItemType Directory -Force -Path $pkgDir | Out-Null
    dotnet pack src/AutoPackages.Abstractions/AutoPackages.Abstractions.csproj --configuration $Configuration --output $pkgDir --no-build
    if ($LASTEXITCODE -ne 0) {
        Write-Error "SDK packing failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    dotnet restore samples/SampleTextService/SampleTextService.csproj --source $pkgDir --source "https://api.nuget.org/v3/index.json"
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Sample service restore failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    dotnet build samples/SampleTextService/SampleTextService.csproj --configuration $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Sample service build failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    dotnet pack samples/SampleTextService/SampleTextService.csproj --configuration $Configuration --output $pkgDir --no-build
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Sample service packing failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 9. Parse metrics directly from Cobertura XML
    $totalLines = 0
    $coveredLines = 0
    $totalBranches = 0
    $coveredBranches = 0
    $totalMethodsCount = 0
    $coveredMethodsCount = 0

    foreach ($covFile in $coverageFiles) {
        [xml]$covXml = Get-Content $covFile.FullName
        $totalLines += [int]$covXml.coverage.'lines-valid'
        $coveredLines += [int]$covXml.coverage.'lines-covered'
        $totalBranches += [int]$covXml.coverage.'branches-valid'
        $coveredBranches += [int]$covXml.coverage.'branches-covered'

        $allMethods = @($covXml.SelectNodes("//method"))
        $totalMethodsCount += $allMethods.Count
        $coveredMethodsCount += @($allMethods | Where-Object {
            $lines = $_.SelectNodes("lines/line")
            ($lines | Where-Object { [int]$_.hits -gt 0 }).Count -gt 0 -or [double]$_.GetAttribute('line-rate') -gt 0
        }).Count
    }

    $linePct = if ($totalLines -gt 0) { [math]::Round(($coveredLines / $totalLines) * 100, 2) } else { 0 }
    $branchPct = if ($totalBranches -gt 0) { [math]::Round(($coveredBranches / $totalBranches) * 100, 2) } else { 0 }
    $methodPct = if ($totalMethodsCount -gt 0) { [math]::Round(($coveredMethodsCount / $totalMethodsCount) * 100, 2) } else { 0 }

    # Parse test totals from TRX
    $totalTests = 0
    $passed = 0
    $failed = 0
    $skipped = 0

    foreach ($trxFile in $trxFiles) {
        [xml]$trxXml = Get-Content $trxFile.FullName
        $counters = $trxXml.TestRun.ResultSummary.Counters
        $totalTests += [int]$counters.total
        $passed += [int]$counters.passed
        $failed += [int]$counters.failed
        if ($counters.skipped) { $skipped += [int]$counters.skipped }
    }

    # 10. Print structured summary to console
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "                   TEST & COVERAGE SUMMARY                " -ForegroundColor Green
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host " Tests executed  : $totalTests (Passed: $passed, Failed: $failed, Skipped: $skipped)" -ForegroundColor $(if ([int]$failed -eq 0) { "Green" } else { "Red" })
    Write-Host " TRX Report      : $($trxFiles[0].FullName)"
    Write-Host " Cobertura XML   : $($coverageFiles[0].FullName)"
    Write-Host " Aggregated Rep  : $(Join-Path $reportDir 'Summary.md')"
    Write-Host "----------------------------------------------------------"
    Write-Host " Metric             Covered / Total     Percentage"
    Write-Host " -----------------  -----------------   ----------"
    Write-Host (" Line Coverage    : {0,5} / {1,-5}       {2,6}%" -f $coveredLines, $totalLines, $linePct)
    Write-Host (" Branch Coverage  : {0,5} / {1,-5}       {2,6}%" -f $coveredBranches, $totalBranches, $branchPct)
    Write-Host (" Method Coverage  : {0,5} / {1,-5}       {2,6}%" -f $coveredMethodsCount, $totalMethodsCount, $methodPct)
    Write-Host "----------------------------------------------------------"
    Write-Host " Assembly Breakdown:"
    foreach ($covFile in $coverageFiles) {
        [xml]$covXml = Get-Content $covFile.FullName
        foreach ($pkg in $covXml.SelectNodes("//package")) {
            $pLinePct = [math]::Round(([double]$pkg.GetAttribute('line-rate')) * 100, 1)
            $pBranchPct = [math]::Round(([double]$pkg.GetAttribute('branch-rate')) * 100, 1)

            $pMethods = @($pkg.SelectNodes(".//method"))
            $pCovMethods = @($pMethods | Where-Object {
                $lines = $_.SelectNodes("lines/line")
                ($lines | Where-Object { [int]$_.hits -gt 0 }).Count -gt 0 -or [double]$_.GetAttribute('line-rate') -gt 0
            })
            $pMethodPct = if ($pMethods.Count -gt 0) { [math]::Round(($pCovMethods.Count / $pMethods.Count) * 100, 1) } else { 0 }

            Write-Host ("   - {0,-26} Lines: {1,4}% | Branches: {2,4}% | Methods: {3,4}%" -f $pkg.name, $pLinePct, $pBranchPct, $pMethodPct)
        }
    }
    Write-Host "==========================================================" -ForegroundColor Green

    if ($testExitCode -ne 0) {
        Write-Error "Test execution completed with failures (exit code $testExitCode)."
        exit $testExitCode
    }

    Write-Host "==> Build and tests completed successfully!" -ForegroundColor Green
}
finally {
    Pop-Location
}
