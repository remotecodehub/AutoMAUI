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

# 9. Validate AutoPackages.ServiceStarter template as external consumer
echo "==> Validating AutoPackages.ServiceStarter template as external consumer..."
TEMPLATE_DIR="$REPO_ROOT/templates/AutoPackages.ServiceStarter"
TMP_DIR="$(mktemp -d 2>/dev/null || mktemp -d -t 'autopkg')"
PROJECT_NAME="ConsumerPluginService"
PROJECT_DIR="$TMP_DIR/$PROJECT_NAME"
OUT_DIR="$TMP_DIR/out"

cleanup_template() {
    dotnet new uninstall "$TEMPLATE_DIR" >/dev/null 2>&1 || true
    rm -rf "$TMP_DIR"
}
trap cleanup_template EXIT

dotnet new install "$TEMPLATE_DIR"
LIST_OUT=$(dotnet new list autosharp-service)
if ! echo "$LIST_OUT" | grep -q "autosharp-service"; then
    echo "ERROR: Template 'autosharp-service' not found in dotnet new list" >&2
    exit 1
fi

dotnet new autosharp-service -n "$PROJECT_NAME" -o "$PROJECT_DIR"
GEN_CSPROJ="$PROJECT_DIR/$PROJECT_NAME.csproj"
if [ ! -f "$GEN_CSPROJ" ]; then
    echo "ERROR: Generated project file not found: $GEN_CSPROJ" >&2
    exit 1
fi

if grep -q "<ProjectReference" "$GEN_CSPROJ"; then
    echo "ERROR: Generated project contains ProjectReference" >&2
    exit 1
fi

if ! grep -q 'PackageReference Include="AutoPackages.Abstractions"' "$GEN_CSPROJ"; then
    echo "ERROR: Generated project missing PackageReference for AutoPackages.Abstractions" >&2
    exit 1
fi

if grep -E -q "(AutoCore|AutoSerialization|\.\./|\.\.\\)" "$GEN_CSPROJ"; then
    echo "ERROR: Generated project contains internal references" >&2
    exit 1
fi

dotnet restore "$GEN_CSPROJ" --source "$PKG_DIR" --source "https://api.nuget.org/v3/index.json"
dotnet build "$GEN_CSPROJ" --configuration "$CONFIGURATION" --no-restore
dotnet pack "$GEN_CSPROJ" --configuration "$CONFIGURATION" --output "$OUT_DIR" --no-build

GEN_NUPKG="$OUT_DIR/$PROJECT_NAME.1.0.0.nupkg"
if [ ! -f "$GEN_NUPKG" ]; then
    echo "ERROR: Expected nupkg not found: $GEN_NUPKG" >&2
    exit 1
fi

cleanup_template
trap - EXIT
echo "    AutoPackages.ServiceStarter template validated successfully!"

# 10. Display summary
if [ -f "$REPORT_DIR/Summary.txt" ]; then
    cat "$REPORT_DIR/Summary.txt"
fi

echo "==> Build and tests completed successfully!"
