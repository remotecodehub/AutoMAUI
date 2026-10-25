[CmdletBinding()]
param(
    [Parameter(Mandatory=$false)][Alias("c")][string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$resultsDir = Join-Path $repoRoot "TestResults"
$reportDir = Join-Path $resultsDir "Report"
$minLineCoverage = if ($env:MIN_LINE_COVERAGE) { [double]::Parse($env:MIN_LINE_COVERAGE, [System.Globalization.CultureInfo]::InvariantCulture) } else { 85.0 }
$minBranchCoverage = if ($env:MIN_BRANCH_COVERAGE) { [double]::Parse($env:MIN_BRANCH_COVERAGE, [System.Globalization.CultureInfo]::InvariantCulture) } else { 85.0 }
$minMethodCoverage = if ($env:MIN_METHOD_COVERAGE) { [double]::Parse($env:MIN_METHOD_COVERAGE, [System.Globalization.CultureInfo]::InvariantCulture) } else { 85.0 }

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

    # 5. Package public SDK and build sample service fixture
    Write-Host "==> Packaging SDK and building sample service fixture..." -ForegroundColor Cyan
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

    # 5.5 Pull HashiCorp Vault Docker image if Docker is running
    try {
        $null = docker info 2>&1
        if ($LASTEXITCODE -eq 0) {
            Write-Host "==> Ensuring hashicorp/vault:latest Docker image is available..." -ForegroundColor Cyan
            docker pull hashicorp/vault:latest | Out-Null
        }
    }
    catch {
        # Non-fatal if Docker is not available in local dev environment
    }

    # 6. Run tests with TRX and Cobertura coverage
    Write-Host "==> Running automated tests ($Configuration)..." -ForegroundColor Cyan
    $testExitCode = 0
    dotnet test AutoMAUI.slnx --configuration $Configuration --no-build --verbosity normal --report-trx --results-directory $resultsDir --coverlet --coverlet-output-format cobertura
    if ($LASTEXITCODE -ne 0) {
        $testExitCode = $LASTEXITCODE
    }

    # 7. Verify required artifacts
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

    # 8. Generate aggregated coverage report
    Write-Host "==> Generating aggregated coverage report..." -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path $reportDir | Out-Null
    $reportsArg = ($coverageFiles | ForEach-Object { $_.FullName }) -join ';'
    dotnet tool run reportgenerator "-reports:$reportsArg" "-targetdir:$reportDir" "-reporttypes:MarkdownSummary;TextSummary;JsonSummary" "-classfilters:+AutoCore*;+AutoSerialization*;+AutoPackages*;+AutoPackages.Abstractions*;"
    if ($LASTEXITCODE -ne 0) {
        Write-Error "ReportGenerator failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 9. Package sample service
    Write-Host "==> Packaging sample service..." -ForegroundColor Cyan
    dotnet pack samples/SampleTextService/SampleTextService.csproj --configuration $Configuration --output $pkgDir --no-build
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Sample service packing failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    # 10. Validate AutoPackages.ServiceStarter template as external consumer
    Write-Host "==> Validating AutoPackages.ServiceStarter template as external consumer..." -ForegroundColor Cyan
    $templateDir = Join-Path $repoRoot "templates/AutoPackages.ServiceStarter"
    $tempBase = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
    $testGuid = [System.Guid]::NewGuid().ToString("N")
    $validationDir = Join-Path $tempBase "AutoPackagesStarterValidation_$testGuid"
    $projectName = "ConsumerPluginService"
    $projectDir = Join-Path $validationDir $projectName
    $genCsproj = Join-Path $projectDir "$projectName.csproj"
    $outputPackageDir = Join-Path $validationDir "out"

    try {
        dotnet new install $templateDir
        if ($LASTEXITCODE -ne 0) { throw "dotnet new install failed with exit code $LASTEXITCODE" }

        $listOutput = dotnet new list autosharp-service
        if ($LASTEXITCODE -ne 0 -or (($listOutput -match "autosharp-service").Count -eq 0)) {
            throw "Template 'autosharp-service' was not found in 'dotnet new list'"
        }

        dotnet new autosharp-service -n $projectName -o $projectDir
        if ($LASTEXITCODE -ne 0) { throw "dotnet new instantiation failed with exit code $LASTEXITCODE" }

        if (-not (Test-Path $genCsproj)) {
            throw "Generated project file not found at: $genCsproj"
        }

        [xml]$csprojXml = Get-Content $genCsproj
        $projRefs = @($csprojXml.SelectNodes("//ProjectReference"))
        if ($projRefs.Count -gt 0) {
            throw "Generated project contains ProjectReference elements: $($projRefs.Count)"
        }

        $pkgRefs = @($csprojXml.SelectNodes("//PackageReference"))
        $sdkPkgRef = $pkgRefs | Where-Object { $_.Include -eq "AutoPackages.Abstractions" }
        if (-not $sdkPkgRef) {
            throw "Generated project missing PackageReference for AutoPackages.Abstractions"
        }

        $rawContent = Get-Content $genCsproj -Raw
        if ($rawContent -match "AutoCore" -or $rawContent -match "AutoSerialization" -or $rawContent -match "\.\./" -or $rawContent -match "\.\.\\") {
            throw "Generated csproj references internal AutoMAUI projects or parent directory paths."
        }

        dotnet restore $genCsproj --source $pkgDir --source "https://api.nuget.org/v3/index.json"
        if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed on generated project with exit code $LASTEXITCODE" }

        dotnet build $genCsproj --configuration $Configuration --no-restore
        if ($LASTEXITCODE -ne 0) { throw "dotnet build failed on generated project with exit code $LASTEXITCODE" }

        dotnet pack $genCsproj --configuration $Configuration --output $outputPackageDir --no-build
        if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed on generated project with exit code $LASTEXITCODE" }

        $nupkgFile = Join-Path $outputPackageDir "$projectName.1.0.0.nupkg"
        if (-not (Test-Path $nupkgFile)) {
            throw "Expected generated package was not found at: $nupkgFile"
        }

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [System.IO.Compression.ZipFile]::OpenRead($nupkgFile)
        try {
            $entryNames = @($zip.Entries | ForEach-Object { $_.FullName })
            $dllEntry = $entryNames | Where-Object { $_ -eq "lib/net10.0/$projectName.dll" }
            if (-not $dllEntry) {
                throw "Package missing assembly: lib/net10.0/$projectName.dll"
            }

            $nuspecEntry = $zip.Entries | Where-Object { $_.FullName -like "*.nuspec" }
            if (-not $nuspecEntry) {
                throw "Package missing .nuspec file"
            }

            $stream = $nuspecEntry.Open()
            $reader = New-Object System.IO.StreamReader($stream)
            $nuspecText = $reader.ReadToEnd()
            $reader.Close()
            $stream.Close()

            [xml]$nuspecXml = $nuspecText
            $depNode = $nuspecXml.SelectNodes("//*[local-name()='dependency'][@id='AutoPackages.Abstractions']")
            if ($depNode.Count -eq 0) {
                throw "Nuspec missing dependency on AutoPackages.Abstractions"
            }

            $allDeps = @($nuspecXml.SelectNodes("//*[local-name()='dependency']"))
            foreach ($dep in $allDeps) {
                if ($dep.id -match "AutoCore" -or $dep.id -match "AutoSerialization") {
                    throw "Nuspec contains unintended internal dependency: $($dep.id)"
                }
            }
        }
        finally {
            $zip.Dispose()
        }

        Write-Host "    AutoPackages.ServiceStarter template validated successfully!" -ForegroundColor Green
    }
    finally {
        dotnet new uninstall $templateDir | Out-Null
        if (Test-Path $validationDir) {
            Remove-Item -Recurse -Force $validationDir -ErrorAction SilentlyContinue
        }
    }

    # 11. Parse aggregated coverage metrics from ReportGenerator Summary.json (or fallback to Cobertura XML)
    $jsonReport = Join-Path $reportDir "Summary.json"
    $gateFailures = [System.Collections.Generic.List[string]]::new()
    $assemblyBreakdownLines = [System.Collections.Generic.List[string]]::new()

    if (Test-Path $jsonReport) {
        $sumData = Get-Content -Raw $jsonReport | ConvertFrom-Json
        $coveredLines = [int]$sumData.summary.coveredlines
        $totalLines = [int]$sumData.summary.coverablelines
        $exactLinePct = if ($totalLines -gt 0) { ($coveredLines / [double]$totalLines) * 100.0 } else { [double]$sumData.summary.linecoverage }
        $coveredBranches = [int]$sumData.summary.coveredbranches
        $totalBranches = [int]$sumData.summary.totalbranches
        $exactBranchPct = if ($totalBranches -gt 0) { ($coveredBranches / [double]$totalBranches) * 100.0 } else { [double]$sumData.summary.branchcoverage }
        $coveredMethodsCount = [int]$sumData.summary.coveredmethods
        $totalMethodsCount = [int]$sumData.summary.totalmethods
        $exactMethodPct = if ($totalMethodsCount -gt 0) { ($coveredMethodsCount / [double]$totalMethodsCount) * 100.0 } else { [double]$sumData.summary.methodcoverage }

        foreach ($asm in $sumData.coverage.assemblies) {
            $aCovLines = [int]$asm.coveredlines
            $aTotLines = [int]$asm.coverablelines
            $aExactLine = if ($aTotLines -gt 0) { ($aCovLines / [double]$aTotLines) * 100.0 } else { [double]$asm.coverage }
            $pLinePct = [math]::Floor(($aExactLine + 1e-9) * 100.0) / 100.0

            $aCovBranches = [int]$asm.coveredbranches
            $aTotBranches = [int]$asm.totalbranches
            $aExactBranch = if ($aTotBranches -gt 0) { ($aCovBranches / [double]$aTotBranches) * 100.0 } elseif ($null -ne $asm.branchcoverage) { [double]$asm.branchcoverage } else { 100.0 }
            $pBranchPct = [math]::Floor(($aExactBranch + 1e-9) * 100.0) / 100.0

            $aCovMethods = [int]$asm.coveredmethods
            $aTotMethods = [int]$asm.totalmethods
            $aExactMethod = if ($aTotMethods -gt 0) { ($aCovMethods / [double]$aTotMethods) * 100.0 } elseif ($null -ne $asm.methodcoverage) { [double]$asm.methodcoverage } else { 100.0 }
            $pMethodPct = [math]::Floor(($aExactMethod + 1e-9) * 100.0) / 100.0

            $asmPass = ($aExactLine -ge $minLineCoverage) -and ($aExactBranch -ge $minBranchCoverage) -and ($aExactMethod -ge $minMethodCoverage)
            $asmStatus = if ($asmPass) { "PASS" } else { "FAIL" }
            $assemblyBreakdownLines.Add(("   - {0,-26} Lines: {1,6}% | Branches: {2,6}% | Methods: {3,6}% | Min: {4}% | [{5}]" -f $asm.name, $pLinePct, $pBranchPct, $pMethodPct, $minLineCoverage, $asmStatus))

            if ($aExactLine -lt $minLineCoverage) {
                $gateFailures.Add("Assembly '$($asm.name)' Line coverage below minimum threshold: actual $pLinePct% < required $minLineCoverage%")
            }
            if ($aExactBranch -lt $minBranchCoverage) {
                $gateFailures.Add("Assembly '$($asm.name)' Branch coverage below minimum threshold: actual $pBranchPct% < required $minBranchCoverage%")
            }
            if ($aExactMethod -lt $minMethodCoverage) {
                $gateFailures.Add("Assembly '$($asm.name)' Method coverage below minimum threshold: actual $pMethodPct% < required $minMethodCoverage%")
            }
        }
    }
    else {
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

        $exactLinePct = if ($totalLines -gt 0) { ($coveredLines / [double]$totalLines) * 100.0 } else { 0.0 }
        $exactBranchPct = if ($totalBranches -gt 0) { ($coveredBranches / [double]$totalBranches) * 100.0 } else { 0.0 }
        $exactMethodPct = if ($totalMethodsCount -gt 0) { ($coveredMethodsCount / [double]$totalMethodsCount) * 100.0 } else { 0.0 }
    }

    $linePct = [math]::Floor(($exactLinePct + 1e-9) * 100.0) / 100.0
    $branchPct = [math]::Floor(($exactBranchPct + 1e-9) * 100.0) / 100.0
    $methodPct = [math]::Floor(($exactMethodPct + 1e-9) * 100.0) / 100.0

    if ($exactLinePct -lt $minLineCoverage) {
        $gateFailures.Add("Line coverage below minimum threshold: actual $linePct% < required $minLineCoverage%")
    }
    if ($exactBranchPct -lt $minBranchCoverage) {
        $gateFailures.Add("Branch coverage below minimum threshold: actual $branchPct% < required $minBranchCoverage%")
    }
    if ($exactMethodPct -lt $minMethodCoverage) {
        $gateFailures.Add("Method coverage below minimum threshold: actual $methodPct% < required $minMethodCoverage%")
    }

    $gatePassed = $gateFailures.Count -eq 0
    $gateStatus = if ($gatePassed) { "PASS" } else { "FAIL" }

    # Parse test totals from TRX
    $totalTests = 0
    $passed = 0
    $failed = 0
    $skipped = 0

    $issue4Total = 0
    $issue4Passed = 0
    $issue4Failed = 0
    $issue4Skipped = 0

    $issue5Total = 0
    $issue5Passed = 0
    $issue5Failed = 0
    $issue5Skipped = 0

    foreach ($trxFile in $trxFiles) {
        [xml]$trxXml = Get-Content $trxFile.FullName
        $counters = $trxXml.TestRun.ResultSummary.Counters
        $totalTests += [int]$counters.total
        $passed += [int]$counters.passed
        $failed += [int]$counters.failed
        if ($counters.skipped) { $skipped += [int]$counters.skipped }

        $unitResults = @($trxXml.TestRun.Results.UnitTestResult)
        foreach ($res in $unitResults) {
            if ($res.testName -match "AutoSerialization\.Tests\.Variable[A-Za-z]+Tests") {
                $issue4Total++
                if ($res.outcome -eq "Passed") {
                    $issue4Passed++
                } elseif ($res.outcome -eq "Failed") {
                    $issue4Failed++
                } else {
                    $issue4Skipped++
                }
            }

            if ($res.testName -match "AutoSerialization\.Tests\.(Secret[A-Za-z]+Tests|HashicorpVault[A-Za-z]+Tests)") {
                $issue5Total++
                if ($res.outcome -eq "Passed") {
                    $issue5Passed++
                } elseif ($res.outcome -eq "Failed") {
                    $issue5Failed++
                } else {
                    $issue5Skipped++
                }
            }
        }
    }

    $issue4Status = if ($issue4Total -gt 0 -and $issue4Failed -eq 0) { "PASS" } else { "FAIL" }
    $issue5Status = if ($issue5Total -gt 0 -and $issue5Failed -eq 0) { "PASS" } else { "FAIL" }

    # 12. Print structured summary to console
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "                   TEST & COVERAGE SUMMARY                " -ForegroundColor Green
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host " Tests executed  : $totalTests (Passed: $passed, Failed: $failed, Skipped: $skipped)" -ForegroundColor $(if ([int]$failed -eq 0) { "Green" } else { "Red" })
    Write-Host " Issue #4 Tests  : $issue4Total (Passed: $issue4Passed, Failed: $issue4Failed, Skipped: $issue4Skipped) [$issue4Status]" -ForegroundColor $(if ($issue4Status -eq "PASS") { "Green" } else { "Red" })
    Write-Host " Issue #5 Tests  : $issue5Total (Passed: $issue5Passed, Failed: $issue5Failed, Skipped: $issue5Skipped) [$issue5Status]" -ForegroundColor $(if ($issue5Status -eq "PASS") { "Green" } else { "Red" })
    Write-Host " Template Valid  : AutoPackages.ServiceStarter (installed, created, restored, built, packed)" -ForegroundColor Green
    Write-Host (" TRX Reports     : {0} file(s) found" -f $trxFiles.Count)
    Write-Host " Cobertura XML   : $($coverageFiles[0].FullName)"
    Write-Host " Aggregated Rep  : $(Join-Path $reportDir 'Summary.md')"
    Write-Host "----------------------------------------------------------"
    Write-Host " Metric             Covered / Total     Percentage   Min    Status"
    Write-Host " -----------------  -----------------   ----------   ----   ------"
    Write-Host (" Line Coverage    : {0,5} / {1,-5}       {2,6}%      {3}%   {4}" -f $coveredLines, $totalLines, $linePct, $minLineCoverage, $(if ($exactLinePct -ge $minLineCoverage) { "PASS" } else { "FAIL" }))
    Write-Host (" Branch Coverage  : {0,5} / {1,-5}       {2,6}%      {3}%   {4}" -f $coveredBranches, $totalBranches, $branchPct, $minBranchCoverage, $(if ($exactBranchPct -ge $minBranchCoverage) { "PASS" } else { "FAIL" }))
    Write-Host (" Method Coverage  : {0,5} / {1,-5}       {2,6}%      {3}%   {4}" -f $coveredMethodsCount, $totalMethodsCount, $methodPct, $minMethodCoverage, $(if ($exactMethodPct -ge $minMethodCoverage) { "PASS" } else { "FAIL" }))
    Write-Host "----------------------------------------------------------"
    Write-Host (" Coverage Gate   : Overall & Per-Assembly Status: {0}" -f $gateStatus) -ForegroundColor $(if ($gatePassed) { "Green" } else { "Red" })
    Write-Host "----------------------------------------------------------"
    Write-Host " Assembly Breakdown:"
    foreach ($line in $assemblyBreakdownLines) {
        Write-Host $line
    }
    Write-Host "==========================================================" -ForegroundColor Green

    if ($testExitCode -ne 0) {
        Write-Error "Test execution completed with failures (exit code $testExitCode)."
        exit $testExitCode
    }

    if ($issue4Failed -gt 0) {
        Write-Error "Issue #4 Variable tests failed: $issue4Failed failure(s) detected."
        exit 1
    }

    if ($issue5Failed -gt 0) {
        Write-Error "Issue #5 Secret tests failed: $issue5Failed failure(s) detected."
        exit 1
    }

    if ($env:GITHUB_STEP_SUMMARY -and (Test-Path $env:GITHUB_STEP_SUMMARY)) {
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "`n### Issue #4 - Variables and Configuration Metrics`n"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Metric | Count | Status |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| :--- | ---: | :--- |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Total Variable Tests | $issue4Total | - |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Passed | $issue4Passed | $(if ($issue4Total -gt 0 -and $issue4Passed -eq $issue4Total) { 'PASS' } else { 'FAIL' }) |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Failed | $issue4Failed | $(if ($issue4Failed -eq 0) { 'PASS' } else { 'FAIL' }) |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Skipped | $issue4Skipped | - |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| **Issue #4 Quality Gate** | **$issue4Total executed** | **$issue4Status** |"

        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "`n### Issue #5 - Secrets and HashiCorp Vault Metrics`n"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Metric | Count | Status |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| :--- | ---: | :--- |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Total Secret Tests | $issue5Total | - |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Passed | $issue5Passed | $(if ($issue5Total -gt 0 -and $issue5Passed -eq $issue5Total) { 'PASS' } else { 'FAIL' }) |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Failed | $issue5Failed | $(if ($issue5Failed -eq 0) { 'PASS' } else { 'FAIL' }) |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| Skipped | $issue5Skipped | - |"
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value "| **Issue #5 Quality Gate** | **$issue5Total executed** | **$issue5Status** |"
    }

    if (-not $gatePassed) {
        foreach ($failure in $gateFailures) {
            Write-Error $failure
        }
        exit 1
    }

    Write-Host "==> Build and tests completed successfully!" -ForegroundColor Green
}
finally {
    Pop-Location
}
