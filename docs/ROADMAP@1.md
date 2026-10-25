### Issue #1 — Automation ZIP

**Status:** Implemented and closed. The portable ZIP package, root layout, deterministic packaging, path safety, resource limits, validation, and safe extraction are established.

- [x] Define ZIP root layout, required/optional files, and workspace-to-archive mapping.
- [x] Implement deterministic path normalization and traversal/collision protections.
- [x] Add archive validation, structured diagnostics, resource limits, and safe extraction.
- [x] Add tests for valid/invalid archives, deterministic output, cancellation, and extraction safety.
- [x] Require root `index.json` and identify `formatVersion` without implementing the full manifest schema.

**Blocking pending work:** None identified for the closed issue.

**Non-blocking follow-up:**
- [ ] Continue regression coverage as manifest/versioning requirements evolve.
- [ ] Keep plugin package restore, discovery, loading, and execution out of ZIP inspection/extraction; those belong to #7, #8, and #13.
