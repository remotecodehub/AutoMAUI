# Issue #28 — AutoMAUI IDE

**Source:** [GitHub Issue #28](https://github.com/remotecodehub/AutoMAUI/issues/28)

**Status:** open

## Checklist and scope outline

## Goal
## Architectural context and order
## Mandatory three-project architecture
### `AutoMAUI.Shared`
- [ ] Shared Razor components/pages where appropriate.
- [ ] Shared view models.
- [ ] Shared UI state and reusable presentation logic.
- [ ] Platform-independent authoring workflows.
- [ ] Integration abstractions consumed by desktop/mobile and web hosts.
- [ ] No platform-specific APIs/dependencies.
- [ ] No duplication of core automation-format/runtime business logic already owned by existing libraries.
### `AutoMAUI`
- [ ] MAUI bootstrap and platform integration.
- [ ] Desktop/mobile lifecycle.
- [ ] Platform-specific services/integrations only where genuinely required.
- [ ] Composition of the shared Razor UI.
- [ ] Host-specific view models only where required by desktop/mobile behavior.
### `AutoMAUI.Web`
- [ ] Web bootstrap, hosting and navigation.
- [ ] Web-specific services/integrations only where genuinely required.
- [ ] Composition of the shared Razor UI.
- [ ] Host-specific view models only where required by web behavior.
## MVVM
- [ ] Observable state/property notifications through CommunityToolkit.Mvvm conventions.
- [ ] Commands through CommunityToolkit.Mvvm conventions.
- [ ] Async operations and cancellation where appropriate.
- [ ] Validation and user-visible error presentation.
- [ ] DI and testability.
- [ ] Unit tests for view-model state transitions.
- [ ] No automation/business logic in Razor code-behind.
## Initial authoring scope
- [ ] Create a new logical automation project through provider-backed storage; do not create a persistent filesystem workspace.
- [ ] Open an existing provider-backed project by ID or import an explicit ZIP package.
- [ ] Browse automation definitions and asset metadata through storage contracts; stream asset content only when needed.
- [ ] Edit automation metadata and configuration.
- [ ] Edit scripts and expressions using the existing representations.
- [ ] Create/edit graph structures using the existing graph model.
- [ ] Display graph nodes, connections and validation diagnostics.
- [ ] Inspect types, service metadata and declared dependencies.
- [ ] Edit variables/environments once #4 contracts are available.
- [ ] Edit secret references without exposing secret values once #5 contracts are available.
- [ ] Manage asset declarations and package-relative paths once #6 contracts are available.
- [ ] Validate provider-backed projects and ZIP packages without requiring a host workspace.
- [ ] Save and reopen provider-backed projects without changing their serialized semantics.
- [ ] Defer Git/version-control integration and automation versioning until after the first complete storage + secrets run; do not initialize repositories or introduce branches/commits/revisions.
- [ ] Invoke CLI-backed build/export operations.
## Graph designer
- [ ] Inspect the existing graph schema/model/validation before selecting a UI library.
- [ ] Select a graph visualization/editing solution compatible with all three hosts only after inspecting the generated projects and requirements.
- [ ] Keep graph persistence and validation in existing platform-independent libraries.
- [ ] Translate UI interactions into the existing graph model.
- [ ] Do not introduce a second graph model that diverges from serialized graph data.
- [ ] Test graph edits and their serialized output.
## AutoSharp CLI integration
- [ ] Investigate CLI executable discovery/installation.
- [ ] Define working-directory handling.
- [ ] Capture stdout/stderr and map diagnostics to UI state.
- [ ] Support cancellation and process errors.
- [ ] Do not assume the CLI exists at a hardcoded path.
- [ ] Do not assume a browser can launch a local executable or access arbitrary user files.
- [ ] Define a web-compatible boundary and document which operations require a server-side service or companion/local CLI.
- [ ] Do not silently duplicate CLI business logic when the CLI cannot be invoked from the browser.
- [ ] It is acceptable to defer unsupported web-host workflows explicitly.
## Security and data boundaries
- [ ] Package inspection/validation must not execute plugin/service code.
- [ ] Secret values must never be displayed, persisted in automation packages, or logged.
- [ ] Web hosting must not be assumed to have arbitrary access to the user's local filesystem.
- [ ] Do not claim untrusted plugin sandboxing unless the repository provides a separately designed and verified isolation mechanism.
- [ ] Preserve existing package-relative path safety.
## Runtime boundary
## Testing
- [ ] Build validation for all three projects.
- [ ] Unit tests for shared view models and application-facing abstractions.
- [ ] Serialization/validation integration tests.
- [ ] Graph editing and persistence tests.
- [ ] CLI integration tests using a fake/controlled CLI executor where practical.
- [ ] Tests proving authoring does not require runtime execution.
- [ ] Host-specific tests where appropriate.
- [ ] Security tests for secret redaction and non-execution during inspection/validation.
## CI and documentation
- [ ] Integrate all three projects and tests into the existing `.github/workflows/build-test.yml` and its current build/test/reporting conventions.
- [ ] Preserve existing coverage thresholds, ReportGenerator flow, GitHub Summary and artifact layout.
- [ ] Document the three-project architecture, project references and host responsibilities.
- [ ] Document how to run desktop/mobile and web hosts.
- [ ] Document shared-vs-host-specific view-model rules.
- [ ] Document the CLI integration boundary and web limitations.
- [ ] Document graph-library adapter decisions and how graph persistence remains model-owned.
- [ ] Document runtime-deferred capabilities.
## Dependencies and relationship
## Acceptance criteria
- [ ] Exactly three UI projects are implemented: `AutoMAUI.Shared`, `AutoMAUI`, and `AutoMAUI.Web`.
- [ ] The implementation uses the three projects already instantiated by the user with `dotnet new maui-blazor-web`; the agent does not recreate them from a template.
- [ ] All three projects build under the repository's .NET 10/CI environment.
- [ ] `CommunityToolkit.Mvvm` 8.4.2 is used consistently, subject to compatibility verification.
- [ ] Shared view models are in `AutoMAUI.Shared` unless host-specific APIs genuinely require otherwise.
- [ ] Desktop/mobile and web hosts compose the same shared Razor authoring UI rather than maintaining duplicate UI implementations.
- [ ] At least the minimum pre-runtime authoring milestone is usable: create/open, edit supported definitions, validate, save/reopen, and package/build through the CLI boundary.
- [ ] Graph editing persists through the existing graph model and does not introduce a divergent UI-only graph model.
- [ ] CLI-owned operations are delegated through a testable integration abstraction; business logic is not duplicated in Razor components or host projects.
- [ ] Web limitations around filesystem/process access are explicitly handled and unsupported capabilities are not falsely advertised.
- [ ] Authoring and validation do not execute automation/plugin code.
- [ ] Required unit, integration, graph, host and security tests pass.
- [ ] Existing CI coverage/reporting infrastructure remains intact.
- [ ] Documentation explains architecture, hosts, MVVM boundaries, CLI integration, graph integration and runtime follow-up.
## Non-goals
## Storage architecture constraint (Issue #6)

## Storage invariants

- [ ] Render projects as logical views over provider-backed storage, not host directories.
- [ ] Use CLI/storage boundaries instead of a parallel filesystem persistence pipeline.
- [ ] Defer Git/versioning until after the first complete storage + secrets run.
- [ ] Generate ZIP artifacts on demand and do not persist asset payloads or secrets in project folders.
