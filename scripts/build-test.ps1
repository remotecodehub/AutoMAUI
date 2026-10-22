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

    # 11. Parse metrics directly from Cobertura XML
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

    # 12. Print structured summary to console
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "                   TEST & COVERAGE SUMMARY                " -ForegroundColor Green
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host " Tests executed  : $totalTests (Passed: $passed, Failed: $failed, Skipped: $skipped)" -ForegroundColor $(if ([int]$failed -eq 0) { "Green" } else { "Red" })
    Write-Host " Template Valid  : AutoPackages.ServiceStarter (installed, created, restored, built, packed)" -ForegroundColor Green
    Write-Host (" TRX Reports     : {0} file(s) found" -f $trxFiles.Count)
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
    $seenPackages = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($covFile in $coverageFiles) {
        [xml]$covXml = Get-Content $covFile.FullName
        foreach ($pkg in $covXml.SelectNodes("//package")) {
            if ($seenPackages.Add($pkg.name)) {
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
