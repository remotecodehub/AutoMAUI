#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$REPO_ROOT"

CONFIGURATION="${1:-Release}"
RESULTS_DIR="$REPO_ROOT/TestResults"
REPORT_DIR="$RESULTS_DIR/Report"

# 1. Clean previous results
rm -rf "$RESULTS_DIR"

# 2. Restore .NET local tools
echo "==> Restoring tools..."
dotnet tool restore

# 3. Restore solution dependencies
echo "==> Restoring solution..."
dotnet restore AutoMAUI.slnx

# 4. Build solution
echo "==> Building solution ($CONFIGURATION)..."
dotnet build AutoMAUI.slnx --configuration "$CONFIGURATION" --no-restore

# 5. Run tests with TRX and Cobertura coverage
echo "==> Running automated tests ($CONFIGURATION)..."
dotnet test AutoMAUI.slnx --configuration "$CONFIGURATION" --no-build --verbosity normal --report-trx --report-trx-filename test-results.trx --coverlet --coverlet-output-format cobertura

# 6. Verify required artifacts exist
if [ ! -f "$RESULTS_DIR/test-results.trx" ]; then
    echo "ERROR: Mandatory test report ($RESULTS_DIR/test-results.trx) was not generated." >&2
    exit 1
fi

COVERAGE_FILE=$(find "$RESULTS_DIR" -maxdepth 1 -name "coverage.cobertura*.xml" | head -n 1)
if [ -z "$COVERAGE_FILE" ]; then
    echo "ERROR: Mandatory coverage report (coverage.cobertura*.xml) was not generated under $RESULTS_DIR." >&2
    exit 1
fi

# 7. Generate aggregated report
echo "==> Generating aggregated coverage report..."
mkdir -p "$REPORT_DIR"
dotnet tool run reportgenerator "-reports:$COVERAGE_FILE" "-targetdir:$REPORT_DIR" "-reporttypes:MarkdownSummary;TextSummary" "-classfilters:+AutoCore*;+AutoSerialization*;+AutoPackages.Abstractions*;"

# 8. Package public SDK and build/pack sample service
echo "==> Packaging SDK and validating sample service..."
PKG_DIR="$RESULTS_DIR/Packages"
mkdir -p "$PKG_DIR"
dotnet pack src/AutoPackages.Abstractions/AutoPackages.Abstractions.csproj --configuration "$CONFIGURATION" --output "$PKG_DIR" --no-build
dotnet restore samples/SampleTextService/SampleTextService.csproj --source "$PKG_DIR" --source "https://api.nuget.org/v3/index.json"
dotnet build samples/SampleTextService/SampleTextService.csproj --configuration "$CONFIGURATION" --no-restore
dotnet pack samples/SampleTextService/SampleTextService.csproj --configuration "$CONFIGURATION" --output "$PKG_DIR" --no-build

# 9. Display summary
if [ -f "$REPORT_DIR/Summary.txt" ]; then
    cat "$REPORT_DIR/Summary.txt"
fi

echo "==> Build and tests completed successfully!"
