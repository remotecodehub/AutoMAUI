# Development Guide

## Source of truth

- `automaui.spec.v0.json` lists the v0 feature scope.
- GitHub issues in milestone `v0` break that scope into implementable units.
- `docs/ARCHITECTURE.md` describes boundaries and design decisions.
- `docs/PROJECT-STRUCTURE.md` records the intended project tree and responsibilities.
- `docs/AUTOMATION-FORMAT.md` records the automation artifact and manifest conventions.

If implementation uncovers a necessary architectural change, update the relevant documentation and specification/issue acceptance criteria in the same change.

## Recommended implementation sequence

1. Define the automation ZIP layout and `index.json` schema.
2. Define stable graph, node, edge, type, expression, service metadata, and execution-result contracts.
3. Implement validation and serialization tests before runtime execution.
4. Create a minimal AutoSharp service package that provides variable set/get, logging, and delay capabilities.
5. Prove the end-to-end path: create graph/model -> serialize -> package ZIP -> invoke AutoSharp -> restore/load service package -> execute -> structured result -> Markdown report.
6. Expand service discovery and lifecycle behavior, then add more service packages.
7. Connect AutoMAUI's graph editor to the canonical model and AutoSharp invocation.
8. Add CI adapters as thin wrappers after the CLI contract is stable.

This sequence is a recommendation; preserve dependencies and acceptance criteria of the milestone issues when planning actual work.

## Validation expectations

- Build all applicable projects with the repository's pinned .NET SDK/toolchain.
- Unit-test graph invariants, type compatibility, expression evaluation, manifest validation, ZIP safety, package marker validation, and result/report serialization.
- Add integration tests for package restore/loading and the complete CLI execution path using a small deterministic automation.
- Test invalid archives, missing package dependencies, unsupported formats, missing secrets, service invocation failures, cancellation, and non-zero exit codes.
- Keep core tests independent of the MAUI UI, networked services, and a specific CI provider where possible.
- Use temporary directories and isolated package caches in tests. Do not rely on the developer's global NuGet configuration or credentials.
- Never commit tokens, credentials, secret values, generated logs, or machine-specific configuration.

## Service package safety

A service package is executable .NET code. Review package source, identity, version, and feed before installation or execution. Do not assume that a NuGet package is safe merely because it can be restored. Keep credentials scoped to the run and expose only the secrets a workflow requires.

## CI and local execution

AutoSharp is the stable execution interface. Local tooling and CI workflows should invoke the same CLI contract and preserve its exit code. Provider-specific code belongs in adapters or scripts, not in AutoCore or AutoRuntime. Reports should be generated from the structured execution result so that multiple output formats agree.

## Coding conventions

Follow the conventions already established by the repository. Keep project references acyclic, public contracts documented, asynchronous I/O cancellable where supported, and failures represented with actionable diagnostics. Prefer focused tests and small end-to-end vertical slices over implementing the full platform before the format and runtime contract are proven.
