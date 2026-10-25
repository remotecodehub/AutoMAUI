# Issue #27 — AutoSharp CLI

**Source:** [GitHub Issue #27](https://github.com/remotecodehub/AutoMAUI/issues/27)

**Status:** open

## Checklist and scope outline

## Goal
## Architectural context
## Project
- [ ] Add a console project named `AutoSharp` and integrate it into `AutoMAUI.slnx`.
- [ ] Inspect the current repository conventions before choosing the final path and references.
- [ ] Target the repository's .NET 10 baseline and preserve nullable/implicit-using conventions.
- [ ] Keep CLI presentation separate from reusable authoring operations.
- [ ] Do not add runtime project references merely to prepare for #13.
## Mandatory CLI framework
- [ ] Consistent root command hierarchy and typed arguments/options.
- [ ] Centralized validation and diagnostics.
- [ ] Consistent exit-code semantics.
- [ ] Cancellation support where applicable.
- [ ] Generated help/usage through `System.CommandLine`.
- [ ] Unit tests for command construction, parsing, validation and dispatch.
- [ ] No business logic embedded in command handlers when it belongs in reusable services/libraries.
## Command inventory
## `new` behavior
- [ ] `new automation` creates a minimal valid logical project through the storage contracts, using the existing format and serializers; it must not create a persistent filesystem workspace.
- [ ] Define project identity, naming, collision behavior and explicit output-path behavior only for exported artifacts.
- [ ] Provider-backed projects must validate, be reopenable by stable project/automation ID, and be packageable on demand.
- [ ] Do not generate a second service-template system.
- [ ] If service creation is exposed, reuse the existing `AutoPackages.ServiceStarter` / `autosharp-service` template rather than duplicating its files or semantics.
## Validation, inspection and build
- [ ] Validation must never execute plugin/service code.
- [ ] Inspection must be read-only and must not restore/load/execute service packages.
- [ ] Build must use the existing automation package/ZIP abstractions and must not be confused with compiling third-party service projects.
- [ ] Clearly distinguish information available now from fields dependent on #4, #5, #6 or #8.
- [ ] Unsafe package paths and malformed packages must produce actionable diagnostics.
- [ ] Secret values must never be printed, persisted in automation packages, or exposed in logs.
## Services and environments
## Architecture
- [ ] Separate command definitions, command handlers and reusable application operations.
- [ ] Reuse `AutoCore`, `AutoSerialization`, `AutoPackages`, `AutoPackages.Abstractions` and other existing contracts where applicable.
- [ ] Do not duplicate serialization, schema validation, graph handling, expression handling, package inspection, service discovery or registry logic.
- [ ] Support temporary directories and deterministic/offline tests.
- [ ] Keep machine-readable output, where justified, as a stable contract separate from human diagnostics.
- [ ] Do not introduce runtime execution semantics or a runtime project.
## Testing
- [ ] Unit tests for command tree construction, parsing, argument/option validation, dispatch, diagnostics, cancellation and exit codes.
- [ ] Storage-contract tests for project creation, validation, inspection and package generation, plus temporary-directory tests only for explicit ZIP/artifact output, collision/overwrite and malformed-input cases.
- [ ] Public process-level integration tests covering exit codes and stdout/stderr where practical.
- [ ] Security/isolation tests proving inspection and validation do not execute plugin code, unexpectedly access the network, or restore packages.
- [ ] Tests for secret redaction and package path safety.
- [ ] Tests for CLI integration must be deterministic and network-independent unless explicitly isolated as integration tests.
## CI and documentation
- [ ] Integrate the CLI into the existing `.github/workflows/build-test.yml` and repository build/test scripts.
- [ ] Preserve the existing coverage thresholds, ReportGenerator flow, GitHub Summary and artifact layout; do not duplicate coverage/report infrastructure without evidence it is necessary.
- [ ] Ensure restore, Release build, tests and existing SDK/template validation remain green.
- [ ] Document installation, invocation, command tree, options, exit codes, diagnostics, output conventions and extension conventions.
- [ ] Document which commands are available before the runtime and which are deferred to #8, #13, #14 and #15.
## Runtime integration boundary
## Relationship with AutoMAUI IDE
## Acceptance criteria
- [ ] A .NET 10 `AutoSharp` executable is part of `AutoMAUI.slnx` and builds in Release under the existing CI environment.
- [ ] All commands use `System.CommandLine`, with the selected compatible package version documented.
- [ ] Help/version, initial provider-backed project creation, validation, supported inspection and deterministic on-demand ZIP generation work without #13.
- [ ] Provider-backed projects pass existing validation and can be reopened by ID and packaged without a persistent host workspace.
- [ ] The final command inventory explicitly identifies implemented, deferred and excluded commands and their dependencies.
- [ ] Inspection and validation never execute plugin code and never leak secret values.
- [ ] CLI handlers delegate to existing contracts/services rather than duplicating domain or serialization logic.
- [ ] Required unit, process-level, temporary-directory and security/isolation tests pass.
- [ ] CI and coverage/reporting remain compatible with the existing workflow.
- [ ] Documentation covers usage, architecture, extension conventions and runtime-deferred work.
- [ ] Runtime follow-up for #13/#14/#15 is explicitly recorded.
## Non-goals
## Storage architecture constraint (Issue #6)

## Storage invariants

- [ ] Create/open logical projects through provider-backed storage; no persistent workspace directory.
- [ ] Generate ZIP artifacts on demand from storage providers.
- [ ] Do not initialize Git or implement history, branches, commits, snapshots, rollback or versioning.
- [ ] Support local Docker in DEV and configurable local/cloud services in AUTOMATION.
