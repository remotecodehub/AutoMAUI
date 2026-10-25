### Issue #12 — Execution context

**Status:** Open.

- [ ] Define stable public service-facing context interfaces using #17's SDK boundary.
- [ ] Define workspace and safe package-relative path semantics.
- [ ] Define access to variables, environment, secrets, and assets.
- [ ] Define cancellation and timeout propagation.
- [ ] Define logging, diagnostics, and execution metadata.
- [ ] Define contract versioning and optional-capability behavior.
- [ ] Add isolation/runtime tests, including a separately compiled plugin consuming #17.

**Blocking dependencies:** #17's public SDK is available; final behavior depends on #4, #5, and #6.

**Non-blocking follow-up:** Concrete context implementations belong in runtime infrastructure, not in the public abstractions package.
