### Issue #9 — Automation graph

**Status:** Implemented and closed. PR #24 was merged into `main` after successful GitHub Actions `workflow_dispatch` validation.

- [x] Define the platform-independent graph document structure.
- [x] Define stable node identity and connectivity.
- [x] Define property, variable, method, and control-flow node kinds.
- [x] Define graph validation and diagnostics.
- [x] Define serialization boundaries and add model/validation tests.
- [x] Keep the graph independent from Cytoscape and UI concerns.
- [x] Do not mark Issue #9 complete until implementation and local test evidence exist.

**Blocking pending work:** None identified; PR #24 merged and the recorded remote validation run passed with 625/625 tests.

**Non-blocking follow-up:** Visual designer integration is not a reason to couple the graph model to UI libraries. Runtime scheduling/execution remains owned by #13. Type system evaluation belongs to #10; expressions belong to #11.
