#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$REPO_ROOT"

CONFIGURATION="${1:-Release}"
RESULTS_DIR="$REPO_ROOT/TestResults"
REPORT_DIR="$RESULTS_DIR/Report"
MIN_LINE_COVERAGE="${MIN_LINE_COVERAGE:-85}"
MIN_BRANCH_COVERAGE="${MIN_BRANCH_COVERAGE:-85}"
MIN_METHOD_COVERAGE="${MIN_METHOD_COVERAGE:-85}"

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

# 5. Package public SDK and build sample service fixture
echo "==> Packaging SDK and building sample service fixture..."
PKG_DIR="$RESULTS_DIR/Packages"
mkdir -p "$PKG_DIR"
dotnet pack src/AutoPackages.Abstractions/AutoPackages.Abstractions.csproj --configuration "$CONFIGURATION" --output "$PKG_DIR" --no-build
dotnet restore samples/SampleTextService/SampleTextService.csproj --source "$PKG_DIR" --source "https://api.nuget.org/v3/index.json"
dotnet build samples/SampleTextService/SampleTextService.csproj --configuration "$CONFIGURATION" --no-restore

# 5.5 Pull HashiCorp Vault Docker image if docker is available
if command -v docker >/dev/null 2>&1 && docker info >/dev/null 2>&1; then
    echo "==> Ensuring hashicorp/vault:latest Docker image is available..."
    docker pull hashicorp/vault:latest >/dev/null 2>&1 || true
fi

# 6. Run tests with TRX and Cobertura coverage
echo "==> Running automated tests ($CONFIGURATION)..."
dotnet test AutoMAUI.slnx --configuration "$CONFIGURATION" --no-build --verbosity normal --report-trx --results-directory "$RESULTS_DIR" --coverlet --coverlet-output-format cobertura

# 7. Verify required artifacts exist
TRX_COUNT=$(find "$RESULTS_DIR" -maxdepth 1 -name "*.trx" | wc -l)
if [ "$TRX_COUNT" -eq 0 ]; then
    echo "ERROR: Mandatory test report (*.trx) was not generated under $RESULTS_DIR." >&2
    exit 1
fi

# 7.1 Parse Issue #4 and Issue #5 specific test metrics from TRX
ISSUE4_TOTAL=0
ISSUE4_PASSED=0
ISSUE4_FAILED=0
ISSUE4_SKIPPED=0

ISSUE5_TOTAL=0
ISSUE5_PASSED=0
ISSUE5_FAILED=0
ISSUE5_SKIPPED=0

for trx in $(find "$RESULTS_DIR" -maxdepth 1 -name "*.trx"); do
    while IFS='|' read -r test_name outcome; do
        [ -z "$test_name" ] && continue
        if echo "$test_name" | grep -E -q "AutoSerialization\.Tests\.Variable[A-Za-z]+Tests"; then
            ISSUE4_TOTAL=$((ISSUE4_TOTAL + 1))
            if [ "$outcome" = "Passed" ]; then
                ISSUE4_PASSED=$((ISSUE4_PASSED + 1))
            elif [ "$outcome" = "Failed" ]; then
                ISSUE4_FAILED=$((ISSUE4_FAILED + 1))
            else
                ISSUE4_SKIPPED=$((ISSUE4_SKIPPED + 1))
            fi
        fi
        if echo "$test_name" | grep -E -q "AutoSerialization\.Tests\.(Secret[A-Za-z]+Tests|HashicorpVault[A-Za-z]+Tests)"; then
            ISSUE5_TOTAL=$((ISSUE5_TOTAL + 1))
            if [ "$outcome" = "Passed" ]; then
                ISSUE5_PASSED=$((ISSUE5_PASSED + 1))
            elif [ "$outcome" = "Failed" ]; then
                ISSUE5_FAILED=$((ISSUE5_FAILED + 1))
            else
                ISSUE5_SKIPPED=$((ISSUE5_SKIPPED + 1))
            fi
        fi
    done < <(grep -oE '<UnitTestResult [^>]+>' "$trx" | awk '
        match($0, /testName="([^"]+)"/, tn) && match($0, /outcome="([^"]+)"/, oc) {
            print tn[1] "|" oc[1]
        }
    ')
done

ISSUE4_STATUS="FAIL"
if [ "$ISSUE4_TOTAL" -gt 0 ] && [ "$ISSUE4_FAILED" -eq 0 ]; then
    ISSUE4_STATUS="PASS"
fi

ISSUE5_STATUS="FAIL"
if [ "$ISSUE5_TOTAL" -gt 0 ] && [ "$ISSUE5_FAILED" -eq 0 ]; then
    ISSUE5_STATUS="PASS"
fi

COVERAGE_FILES=$(find "$RESULTS_DIR" -maxdepth 1 -name "coverage.cobertura*.xml")
if [ -z "$COVERAGE_FILES" ]; then
    echo "ERROR: Mandatory coverage report (coverage.cobertura*.xml) was not generated under $RESULTS_DIR." >&2
    exit 1
fi

COVERAGE_REPORTS=$(echo "$COVERAGE_FILES" | paste -sd ';' -)

# 8. Generate aggregated report
echo "==> Generating aggregated coverage report..."
mkdir -p "$REPORT_DIR"
dotnet tool run reportgenerator "-reports:$COVERAGE_REPORTS" "-targetdir:$REPORT_DIR" "-reporttypes:MarkdownSummary;TextSummary;JsonSummary" "-classfilters:+AutoCore*;+AutoSerialization*;+AutoPackages*;+AutoPackages.Abstractions*;"

# 9. Package sample service
echo "==> Packaging sample service..."
dotnet pack samples/SampleTextService/SampleTextService.csproj --configuration "$CONFIGURATION" --output "$PKG_DIR" --no-build

# 10. Validate AutoPackages.ServiceStarter template as external consumer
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

# 11. Display summary and enforce Coverage Quality Gate (Lines, Branches, Methods >= 85% overall and per assembly)
if [ -f "$REPORT_DIR/Summary.txt" ]; then
    cat "$REPORT_DIR/Summary.txt"
fi

echo "==> Issue #4 Variable Tests: Total ${ISSUE4_TOTAL}, Passed ${ISSUE4_PASSED}, Failed ${ISSUE4_FAILED}, Skipped ${ISSUE4_SKIPPED} [${ISSUE4_STATUS}]"
if [ "$ISSUE4_FAILED" -ne 0 ]; then
    echo "ERROR: Issue #4 Variable tests failed: ${ISSUE4_FAILED} failure(s) detected." >&2
    GATE_FAILED=1
fi

echo "==> Issue #5 Secret Tests: Total ${ISSUE5_TOTAL}, Passed ${ISSUE5_PASSED}, Failed ${ISSUE5_FAILED}, Skipped ${ISSUE5_SKIPPED} [${ISSUE5_STATUS}]"
if [ "$ISSUE5_FAILED" -ne 0 ]; then
    echo "ERROR: Issue #5 Secret tests failed: ${ISSUE5_FAILED} failure(s) detected." >&2
    GATE_FAILED=1
fi

if [ -n "${GITHUB_STEP_SUMMARY:-}" ] && [ -f "$GITHUB_STEP_SUMMARY" ]; then
    cat <<EOF >> "$GITHUB_STEP_SUMMARY"

### Issue #4 — Variables & Configuration Metrics
| Metric | Count | Status |
| :--- | ---: | :--- |
| Total Variable Tests | $ISSUE4_TOTAL | - |
| Passed | $ISSUE4_PASSED | $([ "$ISSUE4_TOTAL" -gt 0 ] && [ "$ISSUE4_PASSED" -eq "$ISSUE4_TOTAL" ] && echo "PASS" || echo "FAIL") |
| Failed | $ISSUE4_FAILED | $([ "$ISSUE4_FAILED" -eq 0 ] && echo "PASS" || echo "FAIL") |
| Skipped | $ISSUE4_SKIPPED | - |
| **Issue #4 Quality Gate** | **$ISSUE4_TOTAL executed** | **$ISSUE4_STATUS** |

### Issue #5 — Secrets & HashiCorp Vault Metrics
| Metric | Count | Status |
| :--- | ---: | :--- |
| Total Secret Tests | $ISSUE5_TOTAL | - |
| Passed | $ISSUE5_PASSED | $([ "$ISSUE5_TOTAL" -gt 0 ] && [ "$ISSUE5_PASSED" -eq "$ISSUE5_TOTAL" ] && echo "PASS" || echo "FAIL") |
| Failed | $ISSUE5_FAILED | $([ "$ISSUE5_FAILED" -eq 0 ] && echo "PASS" || echo "FAIL") |
| Skipped | $ISSUE5_SKIPPED | - |
| **Issue #5 Quality Gate** | **$ISSUE5_TOTAL executed** | **$ISSUE5_STATUS** |
EOF
fi

LINE_COV_ACTUAL=$(awk '/Line coverage:/ { gsub(/%/, "", $3); print $3; exit }' "$REPORT_DIR/Summary.txt" 2>/dev/null || echo "")
BRANCH_COV_ACTUAL=$(awk '/Branch coverage:/ { gsub(/%/, "", $3); print $3; exit }' "$REPORT_DIR/Summary.txt" 2>/dev/null || echo "")
METHOD_COV_ACTUAL=$(awk '/Method coverage:/ { gsub(/%/, "", $3); print $3; exit }' "$REPORT_DIR/Summary.txt" 2>/dev/null || echo "")

if [ -z "$LINE_COV_ACTUAL" ] || [ -z "$BRANCH_COV_ACTUAL" ] || [ -z "$METHOD_COV_ACTUAL" ]; then
    echo "ERROR: Could not extract Line/Branch/Method coverage percentages from $REPORT_DIR/Summary.txt" >&2
    exit 1
fi

GATE_FAILED=0

check_metric() {
    local label="$1"
    local actual="$2"
    local min="$3"
    local passed
    passed=$(awk -v a="$actual" -v m="$min" 'BEGIN { print (a + 0 >= m + 0) ? 1 : 0 }')
    if [ "$passed" -ne 1 ]; then
        echo "ERROR: ${label} coverage below minimum threshold: actual ${actual}% < required ${min}%" >&2
        GATE_FAILED=1
    fi
}

check_metric "Line" "$LINE_COV_ACTUAL" "$MIN_LINE_COVERAGE"
check_metric "Branch" "$BRANCH_COV_ACTUAL" "$MIN_BRANCH_COVERAGE"
check_metric "Method" "$METHOD_COV_ACTUAL" "$MIN_METHOD_COVERAGE"

if [ -f "$REPORT_DIR/Summary.json" ]; then
    echo "==> Assembly Coverage Breakdown:"
    while IFS='|' read -r asm_name asm_line asm_branch asm_method; do
        [ -z "$asm_name" ] && continue
        echo "    - ${asm_name}: Lines ${asm_line}% | Branches ${asm_branch}% | Methods ${asm_method}% (Min: ${MIN_LINE_COVERAGE}%)"
        check_metric "Assembly '${asm_name}' Line" "$asm_line" "$MIN_LINE_COVERAGE"
        check_metric "Assembly '${asm_name}' Branch" "$asm_branch" "$MIN_BRANCH_COVERAGE"
        check_metric "Assembly '${asm_name}' Method" "$asm_method" "$MIN_METHOD_COVERAGE"
    done < <(awk '
        match($0, /"name": "([^"]+)", "classes": [0-9]+, "coverage": ([0-9.]+).*?"branchcoverage": ([0-9.]+).*?"methodcoverage": ([0-9.]+)/, m) {
            print m[1] "|" m[2] "|" m[3] "|" m[4]
        }
    ' "$REPORT_DIR/Summary.json")
fi

if [ "$GATE_FAILED" -ne 0 ]; then
    exit 1
fi

echo "==> Coverage Quality Gate PASSED: Line ${LINE_COV_ACTUAL}%, Branch ${BRANCH_COV_ACTUAL}%, Method ${METHOD_COV_ACTUAL}% (all overall and per-assembly targets >= 85%)"
echo "==> Build and tests completed successfully!"
