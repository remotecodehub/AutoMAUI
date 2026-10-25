### Issue #16 — Format versioning and compatibility

**Status:** Implemented and closed. Current format remains `0.1`; implementation and CI validation were delivered through merged PR #20.

- [x] Define the `major.minor` version syntax and canonical representation.
- [x] Add numeric version parsing/comparison; do not compare version strings lexicographically.
- [x] Add a central compatibility policy and structured classification results/diagnostics.
- [x] Preserve `0.1` as the only currently supported format version.
- [x] Distinguish format version from application, SDK, service-contract, plugin package, and target-framework versions.
- [x] Integrate compatibility validation for ZIP archives and workspace directories.
- [x] Document producer/consumer compatibility, structural validation, and the migration policy.
- [x] Add tests for current, future, older, malformed, and missing versions; archive/workspace validation; and the migration contract.
- [x] Correctly classify a valid unsupported version when the configured supported-version set is non-contiguous (for example, supported `0.1` and `0.3`, declared `0.2`). Add a regression test and document the chosen deterministic classification.
- [x] Define and test behavior for an empty supported-version set and invalid entries in policy configuration: either reject invalid configuration explicitly or document/test a safe deterministic fallback.
- [x] Re-run targeted tests and full Release build/test validation after the fixes; inspect the final diff.

**Blocking pending work:** None identified; PR #20 was merged into `main`.

**Non-blocking follow-up:**
- [ ] No concrete historical migration is required while no real historical format version exists. Do not invent versions or migrations.
- [ ] A future runtime may execute a registered migrator explicitly and validate its output before use; do not silently migrate future versions backward.
- [ ] The full `index.json` schema belongs to #2, not this issue.

**Workflow constraint for follow-up work:** `.github/workflows/build-test.yml` already has test, coverage, report generation, and GitHub Summary steps. Preserve the report-generation steps and the existing Summary structure. Only add/adjust test or coverage production steps if the current workflow demonstrably fails to produce the expected `coverage.cobertura.*.xml` files; avoid duplicating report generation or changing its output layout.
