### Issue #17 — AutoPackages.Abstractions and plugin authoring

**Status:** Implemented and closed. Public SDK package, service-facing contracts, template, sample service, authoring documentation, tests, and CI validation have been delivered.

- [x] Provide the standalone `AutoPackages.Abstractions` NuGet SDK and public service contracts.
- [x] Provide service marker/metadata, capability/type descriptors, execution-context abstractions, and service-contract versioning.
- [x] Add dedicated contract and packaging/independence tests.
- [x] Provide `AutoPackages.ServiceStarter` and the `autosharp-service` template.
- [x] Provide a separately structured `SampleTextService` using the public SDK.
- [x] Document plugin authoring, version domains, build/pack, and user-controlled publishing.
- [x] Add CI coverage for SDK pack, sample package build/pack, template install/discovery/instantiation, generated consumer restore/build/pack, and package dependency isolation.
- [x] Validate the dedicated CI flow recorded in the issue.

**Blocking pending work:** None for #17's own acceptance criteria; its issue is closed.

**Non-blocking follow-up:**
- [ ] Runtime discovery/loading of a third-party service is not proven by the SDK/template validation alone; this is owned by #7 and #8. Do not duplicate the runtime loader in the SDK issue.
