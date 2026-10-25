### Issue #8 — Service discovery and registry

**Status:** Open.

- [ ] Define configured NuGet feeds and secure credential integration using supported NuGet mechanisms.
- [ ] Discover only explicitly marked service packages according to #7 and #17.
- [ ] Restore declared service dependencies and compatible transitive dependencies into a controlled cache.
- [ ] Support third-party feeds/packages without a first-party allowlist.
- [ ] Validate identity, version, framework, contract version, and source before loading.
- [ ] Register capabilities through #17's public contracts.
- [ ] Define cache ownership, updates/removal, conflicts, and recovery.
- [ ] Define and test load/unload isolation limits; do not claim safe unloading without evidence.
- [ ] Add offline unit tests for feed/discovery/restore/cache/lifecycle behavior.

**Blocking dependencies:** #7's package contract, #17's public SDK, and #2's dependency declarations.

**Non-blocking follow-up:** Real external feeds are not required for unit tests; credentials must never be persisted in packages or logs.
