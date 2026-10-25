# Issue #12 — Execution context

**Source:** [GitHub Issue #12](https://github.com/remotecodehub/AutoMAUI/issues/12)

**Status:** open

## Checklist and scope outline

# GOAL
# SERVICE SDK BOUNDARY
# CHECKLIST
- [ ] Define the public service-facing context interfaces and stable contracts.
- [ ] Define logical execution-project identity and safe package-relative path semantics independent of host filesystem paths.
- [ ] Define variable, environment, secret, and asset access.
- [ ] Define cancellation and timeout propagation.
- [ ] Define logging, diagnostics, and execution metadata access.
- [ ] Define contract versioning and behavior for optional capabilities.
- [ ] Add context isolation and runtime tests, including a test plugin compiled against `AutoPackages.Abstractions`.
## Storage architecture constraint (Issue #6)

## Storage invariants

- [ ] Treat workspace as a logical project/package context, never as a required host directory.
- [ ] Use provider-backed definitions/assets and package-relative paths.
- [ ] Resolve secrets through the Issue #5 provider abstraction.
- [ ] Do not initialize Git or introduce revision/versioning concepts.
