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

## Stage 04 — Workflow authoring, shared Core, initial setup, and inference testing

**Goal:** Deliver an Elsa-aligned workflow library, a shared host-independent `AutoMAUI.Client.Core` application layer, a desktop initial setup wizard with backend secret configuration and GPU inference provisioning, an operational inference test chat, a GHCR inference Docker publishing workflow, and a dual-mode `AutoMAUI.Client.Cli` (browser bridge + console workflow agent).

### Stage 04-A — Elsa-aligned workflow authoring completion

- [x] List and inspect workflows through the API.
- [~] Create, edit, and delete workflows using server validation. Create, edit, and confirmed archiving (`PUT /api/workflows/{id}` with `Status = Archived`) are implemented; hard deletion is blocked because `AutoMAUI.Server` does not currently expose a `DELETE /api/workflows/{id}` endpoint.
- [x] Display validation errors and workflow revision information.
- [x] Support loading, empty, error, and confirmation states.
- [x] Verify responsive layouts and accessibility.
- [x] Review the current workflow library against the actual Elsa workflow model (`Elsa.Workflows.Core` `3.11.3`), Server API contracts, supported activities, and translation/execution behavior.
- [x] Identify and replace the bespoke MudBlazor card-based step editor with an Elsa-aligned catalog-driven authoring table consuming `/api/v1/workflows/authoring/catalog`, `/api/v1/workflows/authoring/validate`, and `/api/v1/workflows/authoring`.
- [x] Document that `Elsa.Workflows.Core 3.11.3` is headless (no Elsa Studio designer package in the repository) and operate directly on the Server's canonical Elsa activity catalog and validation pipeline.
- [x] Expose workflow structure, activity identifiers, declared inputs, validation diagnostics, and immutable revisions according to real Server/Elsa contracts without a hard-coded action catalog.
- [x] Keep MudBlazor for application shell, navigation, forms, dialogs, status, and surrounding UX.
- [x] Add serialization round-trip, validation, and workflow authoring tests (`WorkflowLibraryTests`).
- [x] Verify that archived workflows and optimistic concurrency revision behavior remain consistent with the Server API.

### Stage 04-B — Shared Client Core extraction

- [x] Include `AutoMAUI.Client.Core` and `AutoMAUI.Client.Cli` in `AutoMAUI.slnx`.
- [x] Extract typed Server API clients, HTTP transport, options, contracts, JSON serialization, error normalization, connectivity, inference readiness, and workflow editor models into `AutoMAUI.Client.Core` (`net11.0`, independent of MAUI/Blazor/MudBlazor/Server).
- [x] Enforce the allowed reference graph (`Shared -> Core`, `Client -> Shared & Core`, `Web -> Shared`, `Cli -> Core`) with zero circular references and zero Server references.
- [x] Provide host-specific adapters (`MauiSecureSecretStore`, `MauiPreferencesSetupProgressStore`, `DefaultClientHostCapabilities`, `InMemorySecretStore`) outside Core.
- [x] Refactor `AutoMAUI.Client.Shared`, `AutoMAUI.Client`, and `AutoMAUI.Client.Web` to consume `CoreServiceCollectionExtensions.AddAutoMauiClientCore(...)`.

### Stage 04-C — Desktop initial setup wizard

- [x] Implement the 11-step resumable `SetupWizard` (`/setup`) with host-capability gating (`IClientHostCapabilities`) enabling full desktop setup on Windows/MacCatalyst MAUI and displaying unsupported-operation guidance on WebAssembly/mobile.
- [x] Support Server base address validation/override preserving the `http://192.168.3.2:5055/` development default and rejecting `0.0.0.0` and embedded credentials.
- [x] Persist strictly non-sensitive setup progress (`ISetupProgressStore`) and expose future Stage 05 package/action setup extensibility (`ISetupSectionExtension` / `PackageSetupExtensionPlaceholder`).

### Stage 04-D — Backend configuration, inference provisioning, and GHCR Docker publishing

- [x] Add narrowly scoped Server Stage 09.01 follow-up opt-in authenticated `/api/v1/provision/admin/config` endpoint (fail-closed, HTTPS-enforced except loopback/opted-in Development, write-only secrets, never persisted in SQLite or returned in responses) and integrate it in Step 2 of `SetupWizard`.
- [x] Integrate all existing `ProvisionController` contracts (`/api/v1/provision/*`) in Core (`IProvisioningApiClient`), `SetupWizard`, and `InferenceInstances` (`/instances`) supporting RunPod, Vast.ai, and Lambda Cloud while marking Google Colab skipped for current GPU tests due to quota exhaustion.
- [x] Require explicit user confirmation before launching potentially billable GPU instances or terminating active instances, and display aggregate + per-instance health reports (`Healthy`, `Degraded`, `Unhealthy`, `NotConfigured`).
- [x] Create dedicated inference Docker publishing workflow (`.github/workflows/publish-inference-image.yml`) using canonical `docker/Dockerfile`, Docker Buildx, layer caching, GHCR authentication via `GITHUB_TOKEN`, commit SHA + `latest` + optional SemVer tagging, OCI metadata labels, pre-publish and post-publish image verification (`llama-server`, `cloudflared`, API role CPU-only startup, inference role script validation), and PR publish protection.
- [x] Integrate canonical GHCR image reference (`ghcr.io/remotecodehub/automaui-inference:latest`) with tag validation and override support into Core (`DockerImageReference`) and `SetupWizard`.
- [~] Live GitHub Actions execution and GHCR image pull verification (pending commit/push to `main` and GitHub Actions runner execution).

### Stage 04-E — Inference model testing and chat

- [x] Add narrowly scoped Server Stage 09.01 follow-up `POST /api/inference/chat` endpoint delegating to `IInferenceService` / `IInferenceProvider` with bounded prompt/history limits, timeout, cancellation, and zero persistence.
- [x] Implement operational `InferenceChat` page (`/inference-chat`) displaying active provider, model, readiness state, latency, cancel generation, clear conversation, and safe error/timeout handling.
- [x] Add offline unit and integration tests for chat success, empty prompts, and error handling (`SetupAndInferenceChatTests`, `InferenceChatAndAdminConfigTests`).

### Stage 04-F — CLI bridge and console workflow agent

- [x] Implement `AutoMAUI.Client.Cli` Mode A (`--bridge <http_endpoint>`) binding exclusively to `127.0.0.1`, enforcing Host DNS-rebinding checks, explicit trusted Origin allowlist, constant-time `X-AutoMAUI-Bridge-Token` session pairing, 256 KB body limit, and allowlisted Core workflow/execution endpoints.
- [x] Integrate `IBridgeClient` / `HttpBridgeClient` and `BridgeStatusCard` into the WebAssembly host without making non-bridge browser features depend on the bridge.
- [x] Implement `AutoMAUI.Client.Cli` Mode B standalone console workflow agent (interactive REPL + `--command` non-interactive mode + `--help`) delegating all operations to `AutoMAUI.Client.Core` and rejecting secret-bearing CLI arguments.
- [x] Add offline CLI argument, bridge security, and console agent tests (`CliBridgeAndAgentTests`).

### Stage 04-G — Cross-host validation and Stage 04 completion

- [x] Build `AutoMAUI.Client.Core`, `AutoMAUI.Client.Cli`, `AutoMAUI.Client.Shared`, `AutoMAUI.Client.Web`, `AutoMAUI.Client` (`net11.0-windows10.0.19041.0` and `net11.0-android`), and `AutoMAUI.Server` with 0 warnings and 0 errors.
- [x] Run offline client and server test suites using fakes (zero live GPU, Colab, or external provider dependencies).
- [x] Update `src/client/AGENTS.md`, `src/client/ROADMAP.md`, `src/server/ROADMAP.md`, and client architecture documentation (`docs/client/stage04-architecture.md`).
- [~] Live GPU provisioning and macOS/iOS host builds (require external GPU provider credentials and a macOS/Xcode build host).

**Scope boundary:** Do not add a parallel workflow engine or invent Elsa designer APIs. Server changes are strictly limited to the narrowly scoped Stage 09.01 follow-ups (`POST /api/inference/chat` and opt-in authenticated `/api/v1/provision/admin/config`). Do not start Client Stage 05 or Server Stage 10.

## Stage 05 — Public manifest discovery and custom package management

**Goal:** Use the public AutoMAUI manifest as the canonical source of built-in package metadata and custom manifest validation rules, while allowing users to discover and manage compatible action packages.

### Public manifest discovery

- [x] Define a typed client model for the public root manifest.
- [x] Retrieve the canonical manifest from `https://manifest.automaui.tech/automaui.manifest.json`.
- [x] Treat the public manifest as read-only metadata; never attempt to modify or upload changes to the public manifest from the Client.
- [x] Parse and validate manifest format, schema version, manifest version, component identifiers, and compatibility metadata.
- [x] Handle offline access, HTTP failures, invalid JSON, unsupported schema versions, and incompatible manifest versions.
- [x] Use bounded caching and explicit refresh behavior; do not make app startup depend on the public manifest being reachable.
- [x] Discover the built-in AutoMAUI package definition, including `server-api` and MAUI client components.
- [x] Compare the current Client and Server component versions against the built-in manifest compatibility rules.
- [x] Clearly distinguish the latest published manifest from the version currently cached or consumed by the Client.

### Custom manifest validation contract

- [x] Read the `manifestValidation` sub-manifest from the same public root JSON document.
- [x] Use its declared format/schema version and validation rules when parsing custom action manifests retrieved from the Server.
- [x] Validate required fields, identifiers, versions, compatibility, categories, integration families, parameters, outputs, dependencies, and capabilities using the published schema's supported keywords.
- [x] Support parameter metadata including type, required/optional status, defaults, descriptions, allowed values, ranges, and safe regex constraints.
- [x] Prefer structured parameter controls and constraints over free-form text.
- [x] Enforce local validation limits consistent with the public sub-manifest, including payload and collection limits.
- [x] Treat Server-side validation as authoritative; Client validation improves UX but cannot replace Server enforcement.
- [x] Display structured validation diagnostics and identify unsupported schema versions.

### Server registry integration

- [x] Add typed API operations to list and retrieve registered custom action manifests from the Server, following the actual Server API contracts.
- [x] Display action purpose, category, integration family, version, compatibility, parameters, outputs, dependencies, and declared capabilities.
- [x] Distinguish a manifest registered in the Server from an implementation package installed on the current Client host.
- [x] Represent package states such as `Installed`, `Missing`, `UpdateAvailable`, `Disabled`, `Deprecated`, and `Incompatible` in the declarative model and compatibility service.
- [x] Explain when an action is registered on the Server but its implementation is unavailable or incompatible on the current host.
- [x] Do not infer that a registered manifest means that its implementation is installed or executable.

### Package contract and lifecycle

- [x] Define a language-neutral package contract compatible with the public validation sub-manifest.
- [x] Support package metadata for .NET extensions distributed through NuGet and compatible CLI/tool packages implemented in other languages.
- [x] Model package identity, version, compatibility, dependencies, declared capabilities, integrity metadata, and installation requirements.
- [ ] Support integration families such as Selenium, Robot Framework, HTTP/REST, and CLI tooling, including PowerShell and Bash, only when a compatible implementation and authorized execution adapter exist.
- [ ] Define safe discovery, installation, update, disable, and uninstall workflows based on the actual host capabilities.
- [ ] Require explicit user confirmation for installation, update, disable, and removal operations where appropriate.
- [ ] Do not treat uploading or registering a manifest as installing executable code.
- [x] Evaluate package availability and installation constraints separately for MAUI targets and the Web host.
- [ ] Clearly explain when a package cannot run on a particular host, such as browser-hosted WebAssembly or a restricted mobile environment.
- [ ] Do not promise arbitrary CLI execution from platforms that cannot safely or technically support it.

### Parameter-aware UI

- [x] Generate action parameter editors from validated manifest metadata.
- [x] Provide type-aware inputs for supported parameter types.
- [x] Apply required/optional, default, allowed-value, range, and safe pattern constraints in the UI.
- [x] Remove free-form action and parameter entry where a registered manifest provides a structured contract.
- [ ] Preserve free-form fields only where the actual contract explicitly defines an appropriate unstructured input.
- [ ] Show missing, disabled, deprecated, incompatible, or unavailable implementation states before workflow approval.
- [x] Ensure workflow editing references stable action identifiers and manifest versions rather than display names.

### Testing

- [x] Add offline unit tests for public manifest parsing and version compatibility.
- [x] Add tests for custom manifest validation using representative valid and invalid documents.
- [x] Add tests for parameter editors and validation constraints.
- [x] Add tests for package state transitions and missing/incompatible implementations.
- [x] Add tests for unavailable public manifest endpoints and stale cached metadata.
- [x] Use fakes for Server API and package discovery; ordinary tests must not require public network access or install executable packages.

**Scope boundary:** The manifest is declarative metadata, not executable code. Do not let Client package management bypass Server authorization, Elsa support, or execution policies. Do not load arbitrary assemblies or launch unrestricted processes simply because a manifest declares a package or capability.

**Implementation evidence (partial):** Implemented typed public manifest retrieval and compatibility comparison, validation driven by the embedded schema keywords, typed Server registry reads and metadata, catalog-driven fixed-key typed parameter controls, package metadata/state models, and offline tests. The published URL is not used by ordinary tests. Client package inventory and install/update/disable/removal adapters and confirmation flows are still absent; package lifecycle checkboxes remain pending, so Stage 05 is not complete. See `docs/client/stage05-manifests.md`.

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

## Authentication, Instance Lifecycle, and Root Administration UI

- [x] **GPU Instances UI (`InferenceInstances.razor`):** Fixed literal `T4 (x@instance.RequestedGpuCount)` rendering to `T4 (x1)`, added primary connected endpoint highlight, capability-driven `Connect`, `Disconnect`, `Archive` (with confirmation), `Reconcile`, and `Show Archived` controls.
- [x] **Provider Profiles UI (`ProviderProfiles.razor`):** Added `Verify with Provider` live check displaying granular `CredentialStatus` + `RecommendedAction`, and `Reauthenticate / Rotate` workflow with Google Colab ADC guidance.
- [x] **Typed UI Controls:** Replaced free-text CSV scopes in `ApiKeys.razor` with multi-select checkbox `MudSelect`, and replaced free-text GPU Type in `SetupWizard.razor` with server-driven `MudSelect`.
- [x] **Root-Only Server Administration (`/admin` & `NavMenu.razor`):** Hidden from non-Root sessions; provides Reset (with dry-run preview), Allowlisted Runtime Configuration (with secret masking & preview), Safe Supervisor Restart & Health, and Audit History tabs.

**Validation:** `AutoMAUI.Client.Tests` 99 passed, 0 failed (including `AdminAndTypedControlsTests`); `AutoMAUI.Client.Web` and `AutoMAUI.Client` (`net11.0-windows10.0.19041.0`) built with 0 warnings and 0 errors.

## Self-Hosted Inference UI (MAUI Blazor Hybrid & Blazor WebAssembly)

- [x] **Self-Hosted Management Page (`SelfHostedInference.razor`, `/self-hosted`):** Shared MudBlazor UI registered in `NavigationCatalog` for both MAUI and WebAssembly hosts; supports listing, create/edit with URL validation, write-only password-masked API key with explicit Replace/Clear Credential controls, Test Connection with automatic single-model discovery diagnostics, read-only discovered model display, Health check, Connect (disabled until validated) / Disconnect, active banner with direct link to Inference Chat, and Delete with confirmation.

**Validation:** `AutoMAUI.Client.Tests` **103 passed, 0 failed** (including `SelfHostedUiTests`); `AutoMAUI.Client.Web` and `AutoMAUI.Client` (`net11.0-windows10.0.19041.0`) built with 0 warnings and 0 errors.
