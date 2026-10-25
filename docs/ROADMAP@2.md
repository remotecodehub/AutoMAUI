### Issue #2 — Index JSON

**Status:** Implemented and closed. PR #21 was merged into `main`.

- [x] Define and document the complete root `index.json` schema and required fields.
- [x] Define automation identity, entrypoints, graph/script references, and execution settings.
- [x] Define service-package dependency identities, version/range constraints, and relevant source references.
- [x] Define variable, environment, secret, and asset declarations/references.
- [x] Define validation and diagnostics for missing, malformed, conflicting, or unsupported declarations.
- [x] Add serialization, deserialization, and schema-validation tests.
- [x] Validate third-party service dependency declarations without a hardcoded first-party allowlist.
- [x] Ensure manifest validation never restores or executes service packages.

**Blocking pending work:** None identified; acceptance criteria and regression suites were satisfied and the implementation was merged through PR #21.

**Non-blocking follow-up:** Actual service discovery/restore belongs to #8; runtime execution belongs to #13. Do not pull those implementations into manifest parsing.
