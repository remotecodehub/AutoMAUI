### Issue #15 — Reporting

**Status:** Open.

- [ ] Define a reporting-renderer contract.
- [ ] Implement console output.
- [ ] Implement Markdown output.
- [ ] Implement machine-readable JSON output.
- [ ] Define CI annotation integration boundaries.
- [ ] Ensure secret values are masked in reports.
- [ ] Add renderer tests.

**Blocking dependencies:** #14's stable result schema.

**Non-blocking follow-up:** Provider-specific presentation adapters should consume the same structured result rather than change execution semantics.

---

## Global completion and maintenance rules

- [ ] For every issue, link implementation and validation evidence in that GitHub Issue before closure.
- [ ] Preserve separation between public SDK contracts, runtime implementations, package format, service contract version, and NuGet package versions.
- [ ] Add tests with each behavior change. Prefer deterministic, offline unit tests; keep network-dependent integration tests separate.
- [ ] Reuse the existing GitHub Actions test/coverage/report pipeline. Do not duplicate coverage generation or rewrite the existing GitHub Summary layout just to add tests.
- [ ] Update this roadmap when issue order, dependencies, or blocking/non-blocking status changes.
- [ ] Do not mark a task complete based solely on documentation if its acceptance criteria require implementation or test evidence.
