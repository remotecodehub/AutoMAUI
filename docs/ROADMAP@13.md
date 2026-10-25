### Issue #13 — Execution runtime

**Status:** Open.

- [ ] Define the validated package-to-execution lifecycle and execution plan.
- [ ] Integrate declared service dependency restore/resolution from #8.
- [ ] Validate package identity/version/framework/contract compatibility before loading.
- [ ] Register and invoke services through #17's stable contracts.
- [ ] Integrate graph validation and deterministic node execution.
- [ ] Define failure, cancellation, timeout, cleanup, and diagnostics behavior.
- [ ] Add end-to-end tests using a separately built plugin referencing only #17.

**Blocking dependencies:** #2, #3, #7, #8, #9, #10, #11, and #12.

**Non-blocking follow-up:** Inspection and validation must never execute plugin code. Do not claim an untrusted-code sandbox without a separate design and evidence.
