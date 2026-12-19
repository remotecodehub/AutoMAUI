# AutoMAUI Client Roadmap

This is the canonical roadmap for `src/client`. Keep all repository text in en-US. Status markers: `[x]` completed and validated, `[~]` partial/in progress/blocked, `[ ]` not started. Do not mark a stage complete without recorded implementation and validation evidence.

## Stage 01 — Client foundation and shared UI

**Goal:** Establish the MAUI and Web hosts over the shared Razor UI.

- [x] Validate .NET 11 solution and the three existing client projects.
- [x] Configure MudBlazor `9.16.0`, theme, layout, navigation, and responsive shell.
- [x] Remove template/demo content not needed by the product.
- [x] Apply MAUI DevFlow onboarding, architecture, project-structure, current-API, and accessibility guidance.
- [~] Establish approved client test scaffolding (Android MAUI test template and Windows Appium). Offline unit/component tests are in place under `tests/client/AutoMAUI.Client.Tests`; Android device-test template and Windows Appium UI automation remain pending.
- [x] Verify only the permitted client project references exist.

**Scope boundary:** No additional production projects; no server project references; no feature-specific backend assumptions.

## Stage 02 — Server API connectivity

**Goal:** Provide typed, resilient communication with the AutoMAUI server.

- [x] Configure environment-specific API base addresses.
- [x] Add typed API services and centralized JSON/error handling.
- [x] Propagate cancellation and apply sensible request timeouts.
- [x] Represent offline, unauthorized, server-error, and timeout states.
- [x] Add a server connectivity/status view or equivalent diagnostic surface.

**Scope boundary:** The client communicates only through HTTP/established real-time contracts.

## Stage 03 — Inference readiness and startup warm-up

**Goal:** Prepare inference in the background when the application starts, without delaying the user.

- [x] Add typed client operations for requesting inference warm-up and reading inference status, matching the server contract.
- [x] Trigger one best-effort warm-up request during application startup after configuration/API services are available.
- [x] Ensure startup and first render do not await model loading; navigation and non-AI features remain usable.
- [x] Represent lifecycle states (`Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, `Failed`, or server-equivalent).
- [x] Show a useful preparing/unavailable message when an AI feature is opened before inference is ready.
- [x] Provide a user-initiated retry where appropriate; avoid aggressive polling.
- [x] Ensure duplicate startup/resume events do not create concurrent duplicate client operations.
- [x] Explain that a terminated personal Colab runtime cannot be awakened by the app; it must be reconnected through its supported interactive flow.

**Scope boundary:** Warm-up is preparation, not keep-alive. No heartbeat, periodic ping, timer, or repeated request intended to prevent Colab suspension. The client must not contain Colab-specific URLs, credentials, notebook automation, or provider logic.

## Stage 04 — Workflow library and Elsa alignment

**Goal:** Let users manage persisted workflow definitions using the actual Elsa workflow model and the Server's supported integration contracts.

### Existing implementation status

- [x] List and inspect workflows through the API.
- [~] Create, edit, and delete workflows using server validation. Create, edit, and confirmed archiving (`PUT /api/workflows/{id}` with `Status = Archived`) are implemented; hard deletion is blocked because `AutoMAUI.Server` does not currently expose a `DELETE /api/workflows/{id}` endpoint.
- [x] Display validation errors and workflow revision information.
- [x] Support loading, empty, error, and confirmation states.
- [x] Verify responsive layouts and accessibility.

### Required Elsa integration correction

- [ ] Review the current workflow library against the actual Elsa workflow model, Server API contracts, supported activities, and translation/execution behavior.
- [ ] Identify any bespoke MudBlazor card-based workflow representation or editor that bypasses, duplicates, or misrepresents Elsa workflow semantics.
- [ ] Replace any such proprietary workflow representation with an Elsa-aligned workflow list, details, and authoring experience.
- [ ] Use supported Elsa contracts, components, or designer integration where available in the repository's actual Elsa version.
- [ ] Ensure creation and editing operate on the same workflow definition and activity contracts that the Server validates, translates, persists, and executes.
- [ ] Expose workflow structure, activity identifiers, inputs, validation diagnostics, and revisions according to real Server/Elsa contracts.
- [ ] Do not introduce a second client-only workflow model or a hard-coded action catalog.
- [ ] Keep MudBlazor for application shell, navigation, forms, dialogs, status, and surrounding UX; it must not replace Elsa workflow semantics or act as a proprietary workflow designer.
- [ ] Add serialization round-trip, validation, and compatibility tests for workflow authoring.
- [ ] Verify that archived workflows and revision behavior remain consistent with the Server API.

**Scope boundary:** Do not add a parallel workflow engine or invent Elsa designer APIs, packages, or capabilities. Inspect the actual Elsa version and existing Server integration before selecting a UI approach. If a required designer capability is unavailable, document the capability gap and propose a compatible solution instead of silently substituting a proprietary card-based editor. Server contract changes must be limited to defects strictly necessary for correct Elsa integration.

## Stage 05 — Public manifest discovery and custom package management

**Goal:** Use the public AutoMAUI manifest as the canonical source of built-in package metadata and custom manifest validation rules, while allowing users to discover and manage compatible action packages.

### Public manifest discovery

- [ ] Define a typed client model for the public root manifest.
- [ ] Retrieve the canonical manifest from `https://manifest.automaui.tech/automaui.manifest.json`.
- [ ] Treat the public manifest as read-only metadata; never attempt to modify or upload changes to the public manifest from the Client.
- [ ] Parse and validate manifest format, schema version, manifest version, component identifiers, and compatibility metadata.
- [ ] Handle offline access, HTTP failures, invalid JSON, unsupported schema versions, and incompatible manifest versions.
- [ ] Use bounded caching and explicit refresh behavior; do not make app startup depend on the public manifest being reachable.
- [ ] Discover the built-in AutoMAUI package definition, including `server-api` and MAUI client components.
- [ ] Compare the current Client and Server component versions against the built-in manifest compatibility rules.
- [ ] Clearly distinguish the latest published manifest from the version currently cached or consumed by the Client.

### Custom manifest validation contract

- [ ] Read the `manifestValidation` sub-manifest from the same public root JSON document.
- [ ] Use its declared format/schema version and validation rules when parsing custom action manifests retrieved from the Server.
- [ ] Validate required fields, identifiers, versions, compatibility, categories, integration families, parameters, outputs, dependencies, and capabilities.
- [ ] Support parameter metadata including type, required/optional status, defaults, descriptions, allowed values, ranges, and safe regex constraints.
- [ ] Prefer structured parameter controls and constraints over free-form text.
- [ ] Enforce local validation limits consistent with the public sub-manifest, including payload and collection limits.
- [ ] Treat Server-side validation as authoritative; Client validation improves UX but cannot replace Server enforcement.
- [ ] Display structured validation diagnostics and identify unsupported schema versions.

### Server registry integration

- [ ] Add typed API operations to list and retrieve registered custom action manifests from the Server, following the actual Server API contracts.
- [ ] Display action purpose, category, integration family, version, compatibility, parameters, outputs, dependencies, and declared capabilities.
- [ ] Distinguish a manifest registered in the Server from an implementation package installed on the current Client host.
- [ ] Represent package states such as `Installed`, `Missing`, `UpdateAvailable`, `Disabled`, `Deprecated`, and `Incompatible`, according to actual Server and package discovery results.
- [ ] Explain when an action is registered on the Server but its implementation is unavailable or incompatible on the current host.
- [ ] Do not infer that a registered manifest means that its implementation is installed or executable.

### Package contract and lifecycle

- [ ] Define a language-neutral package contract compatible with the public validation sub-manifest.
- [ ] Support package metadata for .NET extensions distributed through NuGet and compatible CLI/tool packages implemented in other languages.
- [ ] Model package identity, version, compatibility, dependencies, declared capabilities, integrity metadata, and installation requirements.
- [ ] Support integration families such as Selenium, Robot Framework, HTTP/REST, and CLI tooling, including PowerShell and Bash, only when a compatible implementation and authorized execution adapter exist.
- [ ] Define safe discovery, installation, update, disable, and uninstall workflows based on the actual host capabilities.
- [ ] Require explicit user confirmation for installation, update, disable, and removal operations where appropriate.
- [ ] Do not treat uploading or registering a manifest as installing executable code.
- [ ] Evaluate package availability and installation constraints separately for MAUI targets and the Web host.
- [ ] Clearly explain when a package cannot run on a particular host, such as browser-hosted WebAssembly or a restricted mobile environment.
- [ ] Do not promise arbitrary CLI execution from platforms that cannot safely or technically support it.

### Parameter-aware UI

- [ ] Generate action parameter editors from validated manifest metadata.
- [ ] Provide type-aware inputs for supported parameter types.
- [ ] Apply required/optional, default, allowed-value, range, and safe pattern constraints in the UI.
- [ ] Remove free-form action and parameter entry where a registered manifest provides a structured contract.
- [ ] Preserve free-form fields only where the actual contract explicitly defines an appropriate unstructured input.
- [ ] Show missing, disabled, deprecated, incompatible, or unavailable implementation states before workflow approval.
- [ ] Ensure workflow editing references stable action identifiers and manifest versions rather than display names.

### Testing

- [ ] Add offline unit tests for public manifest parsing and version compatibility.
- [ ] Add tests for custom manifest validation using representative valid and invalid documents.
- [ ] Add tests for parameter editors and validation constraints.
- [ ] Add tests for package state transitions and missing/incompatible implementations.
- [ ] Add tests for unavailable public manifest endpoints and stale cached metadata.
- [ ] Use fakes for Server API and package discovery; ordinary tests must not require public network access or install executable packages.

**Scope boundary:** The manifest is declarative metadata, not executable code. Do not let Client package management bypass Server authorization, Elsa support, or execution policies. Do not load arbitrary assemblies or launch unrestricted processes simply because a manifest declares a package or capability.

## Stage 06 — Conversational workflow creation

**Goal:** Let users request a workflow proposal using natural language.

- [ ] Add prompt entry and submission/cancellation.
- [ ] Display structured proposals and validation diagnostics.
- [ ] Display stable action identifiers, manifest versions, and parameter values in proposal details.
- [ ] Distinguish an AI proposal from a persisted Elsa workflow.
- [ ] Show when a proposal references a missing, disabled, deprecated, incompatible, or unsupported implementation.
- [ ] Handle inference-not-ready, unavailable-provider, timeout, and model errors.
- [ ] Allow prompt revision and proposal regeneration.
- [ ] Ensure the displayed proposal only contains registered actions and supported Elsa activities.

**Scope boundary:** The Client displays proposals; it does not execute model output or bypass Server validation.

## Stage 07 — Approval and workflow execution

**Goal:** Make user approval explicit and provide execution controls.

- [ ] Review proposal details, Elsa workflow structure, manifest references, and parameter values before approval.
- [ ] Save an approved proposal as a Server-validated, Elsa-compatible workflow.
- [ ] Start, inspect, and cancel executions through the API.
- [ ] Prevent accidental duplicate submissions.
- [ ] Display execution state, outputs, and safe error details.
- [ ] Explain missing, disabled, deprecated, incompatible, or unavailable package implementations before execution.
- [ ] Never interpret manifest registration alone as execution authorization.

## Stage 08 — Execution monitoring

**Goal:** Make workflow execution observable.

- [ ] Display execution history, status, timestamps, and duration.
- [ ] Include safe action/manifest references in execution details where useful.
- [ ] Use bounded polling initially unless an established real-time contract is justified.
- [ ] Recover state after navigation, app suspension, or reconnect.
- [ ] Handle loading, reconnecting, unavailable, and failure states.
- [ ] Present package or action execution failures without exposing secrets or unsafe diagnostics.

## Stage 09 — Cross-host validation and MVP polish

**Goal:** Validate the MVP client on approved targets.

- [ ] Run relevant unit/component tests using fakes for API, inference state, public manifest retrieval, and package discovery.
- [ ] Validate Android using the approved .NET 11 MAUI test template.
- [ ] Validate Windows using Appium.
- [ ] Build and run the Web host; do not add browser tests without authorization.
- [ ] Review accessibility, keyboard/touch behavior, responsiveness, lifecycle, cancellation, and reconnect behavior.
- [ ] Validate public manifest retrieval, caching, schema compatibility, and offline behavior.
- [ ] Validate custom manifest discovery and parameter-aware workflow authoring.
- [ ] Verify host-specific package compatibility and clearly document unsupported installation/execution targets.
- [ ] Record commands, results, known limitations, and screenshots/reports where applicable.

**MVP exit criteria:** A user can connect to the Server, retrieve the public built-in manifest, discover registered custom action manifests, understand package availability and compatibility, describe an automation, review and approve its Elsa-compatible proposal, save and execute a supported workflow, and inspect execution status/history. Inference warm-up is best-effort and does not block the app. Android and Windows validation evidence is recorded; Web host build/run is verified.