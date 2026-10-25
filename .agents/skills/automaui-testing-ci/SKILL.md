---
name: automaui-testing-ci
description: "Add deterministic AutoMAUI tests and integrate them into existing build-test scripts, coverage reports, quality gates, and CI workflows without duplicating the pipeline."
---

# AutoMAUI testing and CI

- Read `docs/DEVELOPMENT.md`, existing test projects, `scripts/build-test.ps1`, `scripts/build-test.sh`, and `.github/workflows/build-test.yml` before changing test infrastructure.
- Use xUnit.v3 with Microsoft.Testing.Platform and standard `Assert.*`; FluentAssertions is prohibited. Use NSubstitute only where useful.
- Cover behavior, invalid input, boundaries/nulls, structured diagnostics, serialization round trips, cancellation, and regressions. Keep tests deterministic and offline unless a separately identified integration test requires otherwise.
- Run targeted tests, then the full Release build-test script where feasible. Observe exit codes and inspect generated TRX, Cobertura, and ReportGenerator artifacts.
- Integrate tests into the existing solution and test discovery. Do not create a second test runner, duplicate coverage collection, weaken the 85% line/branch/method quality gates, or misrepresent skipped tests.
- Preserve the current report artifacts and all existing GitHub Summary sections. Append only additional metrics backed by actual artifacts; do not replace or regenerate the existing summary unnecessarily.
- Make CI fail when required tests/reports/metrics are missing or a required gate fails, using established conventions.
- Never commit or push.
