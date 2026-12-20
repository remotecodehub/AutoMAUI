# AutoMAUI Server Roadmap

This is the canonical roadmap for `src/server`. Keep all repository text in en-US. Status markers: `[x]` completed and validated, `[~]` partial/in progress/blocked, `[ ]` not started. Do not mark a stage complete without recorded implementation and validation evidence.

## Stage 01 — Server foundation

**Goal:** Establish the ASP.NET Core host and enforce the existing project boundaries.

- [x] Validate .NET 11 SDK and `AutoMAUI.slnx`.
- [x] Verify the five existing server projects and allowed project references.
- [x] Configure startup, dependency injection through Composition, configuration, logging, health checks, and consistent error responses.
- [x] Establish test scaffolding under `tests/server/`.
- [x] Add or verify basic CI build/test validation.

**Scope boundary:** No Elsa execution or real model inference in this stage. Do not add production projects.

## Stage 02 — Persistence and core workflow model

**Goal:** Persist the minimum workflow lifecycle required by the MVP.

- [x] Define minimal workflow definition, revision, and execution domain concepts.
- [x] Implement Application use cases and ports for workflow CRUD and validation.
- [x] Implement persistence in Infrastructure using the selected database provider.
- [x] Keep Domain and Application independent of Elsa persistence/runtime types.
- [x] Expose workflow CRUD and validation API endpoints.
- [x] Add unit and persistence integration tests.

## Stage 03 — Elsa workflow execution

**Goal:** Execute validated workflow definitions through Elsa.

- [x] Integrate Elsa in Infrastructure and register it through Composition.
- [x] Define the minimal supported activity catalog and workflow translation boundary.
- [x] Validate workflow definitions before execution.
- [x] Support starting, inspecting, and cancelling executions where supported.
- [x] Persist execution status and correlate each execution with its workflow revision.
- [x] Add integration and end-to-end tests for the execution lifecycle.

## Stage 04 — First automation capabilities

**Goal:** Deliver a small, safe set of useful activities.

- [x] Implement a minimal activity set such as HTTP request, delay, and simple data transformation.
- [x] Define explicit input/output contracts and validation for each activity.
- [x] Apply timeout and cancellation behavior.
- [x] Restrict network destinations and resource consumption according to server policy.
- [x] Do not expose arbitrary shell/process execution, unrestricted filesystem access, or direct database access.

## Stage 05 — GGUF inference provider and lifecycle

**Goal:** Add an inference boundary that can use local or remote GGUF-serving infrastructure.

- [x] Define Application-owned inference ports for model/provider status, warm-up, and structured generation.
- [x] Implement a fake provider for deterministic unit tests.
- [x] Add a minimal HTTP adapter for an OpenAI-compatible `llama.cpp` server, or retain the existing local LLamaSharp adapter where already implemented.
- [x] Keep provider-specific configuration and transport details in Infrastructure.
- [x] Support lazy model initialization and explicit lifecycle states such as `Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, and `Failed`.
- [x] Bound model input/output, concurrency, execution time, and cancellation.
- [x] Add opt-in integration tests against a locally configured GGUF server; do not download models during ordinary builds/tests.

**Local real-model validation notes (Stage 05 extension):**
- **CPU baseline (`LLamaSharp` `0.27.0` + `LLamaSharp.Backend.Cpu` `0.27.0`):** Validated locally with Qwen2.5-1.5B-Instruct Q4_K_M (0/29 GPU layers, 6 threads, context 4096).
- **Vulkan (`LLamaSharp.Backend.Vulkan` `0.27.0`):** Validated locally with isolated single-GPU offloading (`GPUSplitMode.None`) on both AMD Radeon RX 550 (`Vulkan1`, 10/29, 20/29, and 29/29 layers) and NVIDIA GeForce RTX 3060 Laptop GPU (`Vulkan0`, 29/29 layers).
- **CUDA 12 (`LLamaSharp.Backend.Cuda12` `0.27.0`):** Validated locally on NVIDIA GeForce RTX 3060 Laptop GPU (`CUDA0`, `NativeLibraryWithCuda`, 20/29 and 29/29 layers offloaded, verified via `nvidia-smi` VRAM delta) using side-by-side official NVIDIA CUDA 12.9.1 redistributable runtime DLLs (`cudart64_12.dll`, `cublas64_12.dll`) alongside CUDA Toolkit 13.5, with explicit no-silent-fallback enforcement.

**Scope boundary:** The server does not require a GPU, a live Colab session, or a downloaded model for normal startup, build, or unit tests.

## Stage 06 — Optional Google Colab inference environment and warm-up

**Goal:** Allow an already-running personal Colab notebook to serve as an experimental GGUF inference target, without making it a production availability guarantee.

- [x] Document a manual Colab notebook setup that downloads/locates a GGUF model and starts an OpenAI-compatible `llama.cpp` HTTP endpoint while the runtime is active.
- [x] Configure the server's HTTP inference adapter through environment/configuration; do not place notebook URLs or credentials in source code.
- [x] Implement `POST` warm-up behavior that requests model initialization from an available provider and returns promptly with an accepted/in-progress state.
- [x] Implement status retrieval so the client can observe provider/model readiness.
- [x] Make warm-up idempotent and safe under concurrent requests; repeated requests must not create duplicate model loads.
- [x] Return `Unavailable` (or equivalent) when the Colab endpoint cannot be reached or the runtime has ended.
- [x] Document that a terminated personal Colab runtime cannot be started or awakened through a supported external API; a user must reconnect it through the supported interactive Colab experience.
- [x] Ensure warm-up is not a keep-alive mechanism: no periodic pings, heartbeat, scheduled traffic, or attempts to prevent runtime suspension.
- [x] Document ephemeral runtime memory/filesystem and explicit model download/cache behavior.
- [x] Add tests for ready, loading, unavailable/terminated runtime, timeout, cancellation, provider failure, duplicate calls, and concurrency using fakes.

**Scope boundary:** Colab is optional and experimental. Do not automate notebook/browser login, bypass session limits, or make Colab a required production dependency. Do not assume Colab Enterprise is included in the personal Colab free tier.

## Stage 07 — Public manifest and publication infrastructure

**Goal:** Establish a versioned, publicly accessible JSON manifest as the canonical metadata and validation contract for AutoMAUI built-in components and custom action manifests.

### Repository manifest

- [x] Inspect the existing repository, GitHub Pages configuration, workflows, and domain/DNS documentation before making changes.
- [x] Create a `manifest/` directory at the repository root.
- [x] Create and version the canonical JSON file at `manifest/automaui.manifest.json`.
- [x] Define a stable manifest format identifier, schema version, manifest version, publication metadata, and compatibility policy.
- [x] Set the canonical public URL to `https://manifest.automaui.tech/automaui.manifest.json`.
- [x] Ensure the JSON is self-describing and machine-readable by .NET clients, the Server API, and compatible tooling.
- [x] Define stable identifiers and semantic versioning rules for the manifest and its described packages.
- [x] Keep the version-controlled source JSON in the repository's `manifest/` directory. Do not generate the canonical manifest only during CI or store its only copy in the `gh-pages` branch.

### Built-in AutoMAUI package definition

- [x] Define the built-in AutoMAUI package in the root manifest.
- [x] Describe the built-in `server-api` component and the MAUI client components.
- [x] Include component identifiers, purpose, versions, supported platforms, compatibility constraints, dependencies, capabilities, and distribution metadata where applicable.
- [x] Describe the relationship between the Server API and the MAUI clients without conflating their deployment or installation lifecycles.
- [x] Define how clients discover the latest published manifest and determine whether their local version is compatible.
- [x] Define stable package/component identifiers that will not depend on display names.
- [x] Distinguish built-in components from custom action packages registered through the Server.

### Custom manifest validation sub-manifest

- [x] Add a dedicated `manifestValidation` section inside the same root JSON manifest.
- [x] Treat this section as a sub-manifest: it defines the contract and validation rules for custom action manifests registered through the Server.
- [x] Define the accepted custom manifest format identifier and schema version.
- [x] Define required fields, optional fields, data types, maximum lengths, collection limits, identifier formats, and version rules.
- [x] Define validation rules for action identifiers, descriptions, categories, integration families, package identities, versions, compatibility, inputs, outputs, dependencies, and declared capabilities.
- [x] Define parameter contracts, including type, required/optional status, default values, descriptions, allowed values, numeric/string constraints, and optional regular-expression constraints.
- [x] Prefer structured constraints over regular expressions whenever possible.
- [x] Define regex safety requirements, including syntax restrictions, maximum pattern length, bounded execution, and protection against catastrophic backtracking/ReDoS.
- [x] Define compatibility and deprecation metadata, including how incompatible or unsupported manifests must be rejected.
- [x] Define validation error identifiers and machine-readable diagnostics so Server and Client can present consistent feedback.
- [x] Define the distinction between a registered manifest and an installed executable package.
- [x] Ensure the sub-manifest does not authorize arbitrary code, processes, shell commands, filesystem access, network access, or capabilities outside Server policy.
- [x] Declare built-in MCP HTTP (`mcp.http`) and STDIO (`mcp.stdio`) action contracts (explicitly marked `NotImplemented` until authorized runtime adapters exist), add `dnx-tool` and `dotnet-tool` custom package distribution types to `manifestValidation` and its embedded JSON Schema, and cover both with automated validation tests.
- [x] Add cross-platform Appium desktop automation integration families (`appium-windows-desktop` via `appium-wincore-driver` and `appium-macos-desktop` via `appium-mac2-driver`), schema driver/permission validation, fixtures, and automated tests while preserving `appium` (mobile) and `selenium`.

### Publication through GitHub Pages

- [x] Publish the contents of the repository's `manifest/` directory to the root of the `gh-pages` publication branch, so the canonical JSON is available at `https://manifest.automaui.tech/automaui.manifest.json`. *(Verified live for previously published versions; publication of `0.3.0`/`0.4.0` remains pending until committed and pushed to `main`.)*
- [x] Preserve the source directory in the default development branch; publication must not require moving the canonical JSON out of `manifest/`.
- [x] Add or update a GitHub Actions workflow to validate the JSON before publishing it.
- [x] Validate JSON syntax, required metadata, manifest version, schema version, and internal references during CI.
- [x] Publish only validated manifest content.
- [x] Preserve previously published immutable versions when the publication strategy supports versioned artifacts.
- [x] Keep a stable latest-version URL and, where appropriate, immutable version-specific URLs.
- [x] Add the `CNAME` file to the published GitHub Pages root with `manifest.automaui.tech`.
- [x] Configure the repository's GitHub Pages custom domain to `manifest.automaui.tech`. *(Verified via `gh api repos/remotecodehub/AutoMAUI/pages`: `status: "built"`, `cname: "manifest.automaui.tech"`, `source: gh-pages/`.)*
- [x] Document the required DNS record for the `manifest` subdomain, using the GitHub Pages hostname appropriate to the repository owner.
- [x] Verify HTTPS availability and certificate provisioning. *(HTTPS `200 OK`, TLS certificate `approved` through `2027-03-19`, and GitHub Pages **Enforce HTTPS** manually verified by the repository owner in repository Pages settings.)*
- [x] Verify that the public canonical URL returns the latest successfully published JSON without authentication. *(Verified unauthenticated `HTTP 200`; publication of `0.3.0`/`0.4.0` remains pending until committed and pushed to `main`.)*
- [x] Verify content type, cache behavior, and publication consistency. *(Verified `Content-Type: application/json; charset=utf-8`, `Cache-Control: max-age=600`.)*
- [x] Document how to publish a new manifest version and how to recover from an invalid publication.

**Scope boundary:** The public manifest is declarative metadata, not an executable package repository. Publishing a manifest must never install or execute code. Do not put secrets, credentials, private endpoints, or environment-specific configuration in the public JSON. Do not assume that a DNS record or GitHub Pages configuration has been completed until verified.

## Stage 08 — Action manifest registry and validation contracts

**Goal:** Allow the Server to register, validate, version, and expose custom action manifests that conform to the public validation sub-manifest.

### Manifest registry

- [x] Implement Application-owned use cases and ports for custom action manifest registration and lifecycle management.
- [x] Implement create, list, get, update, deactivate, and remove operations according to the existing application conventions.
- [x] Persist registered manifest metadata and version information through Infrastructure.
- [x] Expose documented HTTP API contracts for registry operations.
- [x] Keep Domain and Application independent of HTTP, persistence provider, and executable package implementation details.
- [x] Enforce stable action identifiers and version-aware updates.
- [x] Reject duplicate identifiers, invalid version transitions, malformed manifests, and unsupported schema versions.
- [x] Enforce ownership and tenant boundaries according to the existing security model. *(Implemented via `IManifestOwnerContext` / `HttpManifestOwnerContext`; full authentication remains scoped to Stage 11.)*
- [x] Record audit metadata for registration and lifecycle changes.

### Validation against the public sub-manifest

- [x] Load and validate custom manifest documents against the validation contract defined in the public root manifest.
- [x] Define a safe strategy for consuming the public validation contract, including version compatibility and behavior when the public URL is unavailable.
- [x] Avoid making every registry operation depend on a live external HTTP request.
- [x] Ensure the Server can validate against a known, compatible schema version and report which version was used.
- [x] Reject unknown fields when prohibited by the contract, invalid types, missing required values, excessive payload sizes, and malformed nested structures.
- [x] Validate parameter definitions and structured constraints.
- [x] Apply safe regex validation and bounded matching.
- [x] Treat all submitted manifest content as untrusted input.
- [x] Return actionable, structured validation diagnostics.

### Action and package contract

- [x] Define a language-neutral action manifest contract.
- [x] Support integration families such as Selenium, Robot Framework, HTTP/REST, and CLI tooling.
- [x] Describe action purpose, category, parameters, outputs, package identity, version, dependencies, compatibility, and declared capabilities.
- [x] Support implementations distributed as .NET extensions/NuGet packages or compatible CLI/tool packages implemented in other languages.
- [x] Define the package-to-manifest relationship without requiring the Server to execute uploaded package contents.
- [x] Distinguish a manifest registered in the Server from an implementation installed and available on a Client host.
- [x] Expose registry metadata and package availability information through typed API contracts.
- [x] Do not allow manifest declarations to expand Server execution permissions.

### Elsa integration and policy enforcement

- [x] Connect registered and enabled action manifests to workflow validation and the supported Elsa activity catalog.
- [x] Define the translation boundary between a manifest-backed action reference and an actual supported Elsa activity or adapter.
- [x] Reject unknown action identifiers, unsupported versions, incompatible actions, missing parameters, invalid types, and violated constraints.
- [x] Ensure a registered manifest alone does not make an action executable.
- [x] Require an installed, compatible, explicitly supported implementation and an authorized execution adapter before execution.
- [x] Keep execution under the existing Server policy and Elsa runtime boundaries.
- [x] Preserve timeout, cancellation, network restrictions, resource limits, and safe error handling.
- [x] Do not enable arbitrary shell/process execution, unrestricted filesystem access, direct database access, or unrestricted network access through custom manifests.

### Testing

- [x] Add unit tests for manifest parsing, schema validation, identifiers, versions, parameter constraints, and compatibility.
- [x] Add persistence integration tests for registry lifecycle and version history.
- [x] Add API contract tests for registration, listing, retrieval, update, deactivation, and removal.
- [x] Add tests for malformed, oversized, malicious, unsupported, and incompatible manifests.
- [x] Add regex safety and ReDoS-related tests.
- [x] Add workflow validation tests for registered, disabled, deprecated, missing, incompatible, and unsupported actions.
- [x] Add tests proving that registering a manifest does not execute or load its implementation.

**Scope boundary:** This stage delivers declarative registry, validation, and workflow integration only. It does not implement arbitrary package execution or an unrestricted plugin runtime.

## Stage 09 — Natural-language workflow proposals

**Goal:** Convert user intent into validated structured workflow proposals.

- [x] Build prompts and schemas from registered, enabled, compatible action manifests and the supported Elsa activity catalog.
- [x] Generate structured proposals through the Application inference port.
- [x] Include stable action identifiers, manifest versions, and parameter contracts in the proposal context.
- [x] Strictly validate schema, action identifiers, manifest versions, arguments, compatibility, and policy constraints.
- [x] Reject proposals that reference unknown, disabled, deprecated, incompatible, or unsupported actions.
- [x] Return actionable validation diagnostics for invalid proposals.
- [x] Require explicit user approval before saving or executing a proposal.
- [x] Add tests for malformed, unsupported, stale, incompatible, and malicious model output.
- [x] Ensure proposal generation cannot invent executable capabilities beyond registered manifests and supported Elsa activities.

## Stage 09.01 — Portable GPU Inference Infrastructure and Compute Provisioning

**Goal:** Enable portable Docker-based GPU inference across external compute providers (RunPod, Vast.ai, Lambda Cloud) while preserving Google Colab as a first-class notebook provider, managed centrally through `ProvisionController` and comprehensive inference health checks.

- [x] **Portable Docker inference runtime:** Multi-stage `docker/Dockerfile` (`linux/amd64`, `api` and `inference` roles via `AUTOMAI_CONTAINER_ROLE`, precompiled CUDA 12.8 & Vulkan `llama-server` binaries selected once at startup via `AUTOMAI_INFERENCE_BACKEND`, native endpoint `HEALTHCHECK`, minimal `entrypoint.sh`, `.dockerignore`, and `docker-compose.yml`) implemented and locally Docker-built/validated without GPU hardware.
- [x] **Native ASP.NET Core health checks:** Replaced script-based API health monitoring with granular ASP.NET Core Health Checks on `/health/live` (`self`) and `/health/ready` (`readiness`, `server_configuration`, `inference_provider`, `model_availability`) distinguishing `unconfigured`, `configured`, `unavailable`, `unhealthy`, and `ready` states.
- [x] **Server Model Management API (`/api/v1/models`):** Moved GGUF model discovery, configuration, authenticated Hugging Face download, atomic `.part` verification, cache reuse, and cancellation from shell scripts into Application/Infrastructure services and `ModelsController`.
- [x] **Scalar REST API documentation:** Integrated `Scalar.AspNetCore` (`3.6.0`) reusing native ASP.NET Core OpenAPI generation at `/scalar` and `/openapi/v1.json`, gated by `AUTOMAI_SCALAR_ENABLED` (`false` by default in Production, `true` in Development, fail-fast on invalid booleans).
- [x] **GPU-independent Docker CI & workflow path filters:** Updated `.github/workflows/publish-inference-image.yml` for GPU-independent image/binary/dependency/config validation and added `paths` filters across `.github/workflows/*.yml`.
- [x] **llama.cpp integration:** `llama-server` built into the portable inference runtime with NVIDIA CUDA support, configurable context/GPU layers/batch/parallel settings, `/v1/models` and `/v1/chat/completions`, and `LLAMA_API_KEY` environment-based Bearer auth.
- [x] **Hugging Face model provisioning:** Authenticated `HF_TOKEN` download (stdin curl config, zero CLI/log exposure), local cache reuse, atomic `.part` transfer verification, and configurable `HF_REPO_ID` / `HF_FILENAME` / `HF_REVISION` / `AUTOMAI_MODEL_PATH` / `AUTOMAI_MODELS_DIR`.
- [x] **Cloudflare Tunnel integration:** Mode A (ephemeral Quick Tunnel URL extraction) and Mode B (Named Tunnel via `CLOUDFLARE_TUNNEL_TOKEN` / `TUNNEL_TOKEN` env var) plus direct-endpoint (`none`) support.
- [x] **Compute provider abstraction:** Domain `ProvisioningOperation` aggregate, unified lifecycle states, `IComputeProvider`, `IComputeProviderRegistry`, `IProvisioningRepository`, and `IInferenceProvisioningService` keeping provider details strictly in Infrastructure.
- [x] **Google Colab notebook provisioning:** First-class `ColabNotebookComputeProvider` reusing `docs/server/colab/automaui_gguf_inference.ipynb` and `scripts/start.sh` (`--status`/`-s`, `--reset`), validating ADC credentials, required secrets, and all 6 notebook cell IDs, handling quota/timeout/disconnection, and extracting Quick Tunnel endpoints.
- [x] **RunPod integration:** `RunPodComputeProvider` integrating RunPod REST API v1 for pod creation, GPU/volume config, portable inference image deployment, status/endpoint polling, termination, and error classification.
- [x] **Vast.ai integration:** `VastAiComputeProvider` integrating Vast.ai REST API v0 for GPU/VRAM/price offer discovery, container creation with the same portable image, status/endpoint discovery, and termination.
- [x] **Lambda Cloud integration:** `LambdaCloudComputeProvider` integrating Lambda Cloud REST API v1 for VM launch (with documented SSH key requirement), status/IP discovery, and termination.
- [x] **ProvisionController:** Versioned `/api/v1/provision` REST endpoints for provisioning, instance/active/detail listing, Colab status, current ready endpoint, health checks, refresh, retry, and explicit termination with secret redaction and OpenAPI docs.
- [x] **Inference lifecycle management:** EF Core SQLite persistence (`ProvisionedInferenceInstances` migration `20261219040000_AddInferenceProvisioning`), duplicate active provisioning prevention, stale endpoint tracking, and optional lifetime/idle policies disabled by default.
- [x] **Inference health checks:** `HttpInferenceEndpointHealthChecker` performing independent bounded `/v1/models` and real `/v1/chat/completions` generation smoke tests across all active instances with `Healthy`/`Degraded`/`Unhealthy`/`NotConfigured` aggregation.
- [x] **Security and secrets:** Zero credentials persisted in SQLite, baked into Docker layers, passed via CLI arguments, or exposed in API/health responses.
- [x] **Automated testing:** Offline unit and HTTP integration tests covering domain lifecycle, Cloudflare modes, Docker/script invariants, Colab CLI/notebook provider, RunPod, Vast.ai, Lambda Cloud, multi-provider health checks, and `ProvisionController` secret redaction.
- [x] **Operational documentation:** Documented in `docs/server/portable-gpu-inference.md` covering Docker roles, env vars, Colab/RunPod/Vast.ai/Lambda setup, `ProvisionController`, health checks, long-running sessions, and cost control.
- [x] **Stage 09.01 follow-up (Client Stage 04 prerequisites):** Added bounded, non-persisted `POST /api/inference/chat` on `InferenceController` delegating to `IInferenceService` / `IInferenceProvider`, and fail-closed, opt-in authenticated `GET`/`PUT /api/v1/provision/admin/config` on `ProvisionController` (`X-AutoMAUI-Admin-Key`, HTTPS-enforced except loopback/opted-in Development, secret-free metadata responses only), covered by `InferenceChatAndAdminConfigTests`.

**Scope boundary:** Real external GPU provisioning and live Docker daemon build tests remain opt-in/host-dependent and never run automatically in ordinary CI.

## Stage 09.02 — Kaggle Free GPU Inference Provider

**Goal:** Add Kaggle Notebooks (`ComputeProviderKind.Kaggle`) as an independent, free, quota-limited batch/notebook GPU compute provider without replacing Google Colab or violating Kaggle platform usage constraints.

- [x] **Provider identity & architecture:** Added `ComputeProviderKind.Kaggle = 4`, `ProvisioningLifecycleState.Completed = 14`, `KaggleExecutionMode` (`Interactive` / `Programmatic`), and `KaggleNotebookComputeProvider` registered in `IComputeProviderRegistry` while preserving all existing providers untouched.
- [x] **Verified Kaggle CLI 2.2.5 integration:** Implemented authentication validation (`KAGGLE_API_TOKEN`, `~/.kaggle/access_token`, legacy `~/.kaggle/kaggle.json`, read-only `kaggle kernels list --mine --page-size 1`), `kaggle kernels push` (`--no-run` for Interactive, `-t` + `--accelerator` for Programmatic), `kaggle kernels status`, and `kaggle kernels output`.
- [x] **Kaggle notebook template:** Added PyTorch-free `docs/server/kaggle/automaui_gguf_inference.ipynb` with all 6 required AutoMAUI cell IDs, Kaggle Secrets `HF_TOKEN` support, lightweight `llama.cpp` smoke test, and structured `/kaggle/working/automaui_inference_result.json` output.
- [x] **Strict endpoint isolation & policy compliance:** Enforced `TunnelMode.None` (rejecting Cloudflare Tunnel), prohibited fabricating `InferenceEndpoint` or transitioning completed Kaggle batch runs to `Ready`, ensured `GET /api/v1/provision/endpoint` never selects a Kaggle notebook URL, and avoided keep-alive/heartbeat traffic or destructive `kaggle kernels delete` calls.
- [x] **Persistence & provider discovery:** Added additive EF Core migration `20261219050000_AddKaggleNotebookMetadata` for non-secret notebook metadata (`NotebookUrl`, `ExecutionMode`, `DetectedAccelerator`, `OutputArtifactsSummary`, `CompletedAtUtc`) and `GET /api/v1/provision/providers` capability/cost metadata.
- [x] **Automated tests & documentation:** Added offline unit and HTTP integration tests in `KaggleNotebookProviderTests.cs` and documented Kaggle setup, CLI 2.2.5 contract, and limitations in `docs/server/portable-gpu-inference.md`.

**Scope boundary:** Kaggle Notebooks is a batch/notebook provider without a supported persistent HTTP inference endpoint. Real Kaggle runs require user credentials and remain outside ordinary CI.

## Stage 10 — Execution visibility and operational behavior

**Goal:** Expose execution progress and recoverable operational state.

- [ ] Expose execution status, history, timestamps, results, and safe diagnostics.
- [ ] Include action/manifest references in execution diagnostics where useful, without exposing secrets.
- [ ] Use polling initially unless a real-time transport is justified by measured requirements.
- [ ] Support correlation IDs and state recovery after API process restarts where persistence permits.
- [ ] Add end-to-end coverage for manifest discovery, proposal, approval, save, execute, and inspect.
- [ ] Ensure inference unavailability does not prevent non-AI workflow operations.
- [ ] Ensure missing or incompatible custom implementations fail safely and provide actionable diagnostics.

## Stage 11 — MVP hardening and deployment readiness

**Goal:** Prepare the smallest viable server deployment.

- [ ] Review authentication/authorization requirements for the MVP deployment.
- [ ] Review manifest registration, tenant ownership, package trust, and execution authorization boundaries.
- [ ] Apply request limits, resource limits, timeouts, secret handling, and safe logging.
- [ ] Document container build/run configuration and environment variables.
- [ ] Validate database migrations, persistence, restart behavior, and interrupted execution recovery.
- [ ] Document that inference may be unavailable when an optional Colab runtime is disconnected.
- [ ] Validate the public manifest publication process and behavior when the public manifest endpoint is unavailable.
- [ ] Run all applicable unit, integration, and end-to-end tests; record skipped tests and external prerequisites.
- [ ] Record deployment and operational limitations accurately.

**MVP exit criteria:** The Client can discover the public built-in manifest, retrieve registered custom action manifests, determine package compatibility, create and validate a manifest-backed workflow, persist it, obtain a structured AI proposal when an inference provider is available, require explicit approval, start a supported Elsa execution, and retrieve its status/result. Manifest registration does not execute code. Server startup and non-AI features remain functional without a GGUF model or active Colab runtime. Colab warm-up is best-effort and never represented as a way to revive a terminated personal runtime.


## Identity, RBAC, Provider Profiles and Operational Setup

**Goal:** Secure the orchestration API and manage provider accounts, tunnel configuration, and first-run setup.

- [x] **ASP.NET Core Identity:** `ApplicationUser` persisted in the existing SQLite database via additive migration `20261219060000_AddIdentityRbacProfilesAndAudit`; registration with email verification, JWT login, lockout, email-based 2FA, password recovery/change, rate limiting. Validated by `IdentityRbacAndBootstrapTests`.
- [x] **RBAC:** 8 roles and granular permission policies on all controllers; Root cannot be demoted or disabled through ordinary endpoints.
- [x] **API keys:** `X-Api-Key` scheme, SHA-256 hashed storage, one-time disclosure, scopes, expiry, revocation.
- [x] **Root bootstrap:** idempotent seeding via `SEED_USER_EMAIL` with CSPRNG temporary password delivered over SMTP; rolled back if delivery fails.
- [x] **Provider profiles:** multi-account CRUD/validate/set-default, explicit selection bound to `ProvisioningOperation.ProviderProfileId`, no fallback or rotation.
- [x] **Cloudflare Named Tunnel:** `TUNNEL_TOKEN` + `CLOUDFLARE_TUNNEL_HOSTNAME`, non-secret configuration endpoint.
- [x] **Health checks and setup status:** native checks (`/health/live`, `/health/ready`, `/health`) with anonymous redaction in Production; 15-stage `/api/v1/setup/status`.
- [x] **Local startup:** root `start.ps1`, `.env.example`, `docs/server/identity-rbac-setup.md`.
- [~] **Not yet verified:** real SMTP delivery and real provider credentials (tests use fakes); the `TestRootAuthenticationHandler` test stub applies only to legacy tests.

**Validation:** server suite 226 passed, 5 skipped (opt-in GGUF), 0 failed; Client suite 81 passed.

## Authentication, Instance Lifecycle, and Root Administration Overhaul

**Goal:** Deliver granular provider credential validation and Google Colab ADC renewal, authoritative GPU instance connection/disconnection/archival/reconciliation, and Root-only operational administration.

- [x] **Granular credential validation & ADC renewal:** `CredentialValidationStatus` (`Valid`, `Disabled`, `Missing`, `Malformed`, `Expired`, `Revoked`, `RefreshFailed`, `Unauthorized`, `ProviderUnavailable`), live Google OAuth token refresh check (`POST /api/v1/provider-profiles/{id}/validate?verifyWithProvider=true`), and write-only encrypted secret rotation without `.env` edits or container restart.
- [x] **GPU instance lifecycle & capabilities:** Additive migration `20261220000000_AddInstanceConnectionArchiveAndRuntimeConfig` (`IsConnected`, `IsArchived`, `ArchivedAtUtc`), single active connected endpoint enforcement (`POST /api/v1/provision/instances/{id}/connect`, `/disconnect`, `/archive`, `POST /api/v1/provision/reconcile`), and explicit provider capability metadata (`SupportedGpuTypes`, `SupportsStopSuspend = false` for Google Colab).
- [x] **Root-only Server Administration (`/api/v1/admin`):** Granular reset (`POST /api/v1/admin/reset`) with dry-run preview and encryption-key/SQLite preservation, allowlisted runtime configuration (`GET/POST/PUT /api/v1/admin/config`) with secret masking (`********`) and `ISecretStore` persistence, safe host-supervisor restart (`GET /api/v1/admin/restart/status`, `POST /api/v1/admin/restart`, never mounting `/var/run/docker.sock`), and audit history (`GET /api/v1/admin/audit`).
- [x] **Selectable API key permissions:** `GET /api/v1/api-keys/permissions` returning authoritative caller-grantable permission scopes.
- [x] **Documentation:** `docs/server/admin-reset-and-lifecycle.md`.

**Validation:** `AdminOverhaulTests` 3 passed, 0 failed (full Server suite: 233 passed, 5 skipped opt-in GGUF, 1 pre-existing `EmbeddedLlamaSharpProviderTests` failure unrelated to this overhaul); Client suite 99 passed, 0 failed.

## Google Colab Execution Fixes & Self-Hosted Inference Provider

- [x] **Google Colab notebook & backend diagnostics:** Fixed missing remote `--env` forwarding in `ColabNotebookComputeProvider` (verified against `google-colab-cli 0.8.1`), excluded manual `automaui-colab-shutdown` cell during automated runs, fixed Cell 2–7 dependency ordering/idempotency/CPU fallback/DNS-tunnel retries in `docs/server/colab/automaui_gguf_inference.ipynb`, added per-cell failure classification and secret-redacted `OutputArtifactsSummary` preservation.
- [x] **Self-Hosted OpenAI-Compatible `IInferenceProvider`:** Added `SelfHostedInferenceProfile` aggregate, additive migration `20261220010000_AddSelfHostedInferenceProfiles`, `SsrfSafeSelfHostedEndpointValidator`, `SelfHostedInferenceProvider` (`IInferenceProvider`), `DynamicInferenceProviderRouter` (live switching without server restart or automatic fallback), `SelfHostedInferenceService` (strict single-model `/models` discovery and encrypted `ISecretStore` credential isolation), and `/api/v1/inference/self-hosted` REST API.
- [x] **Documentation:** `docs/server/self-hosted-and-colab-execution.md`.

**Validation:** `ColabNotebookProviderTests` + `ColabExecutionAndDiagnosticsTests` + `SelfHostedInferenceTests` + `SecretManagementTests` + `AdminOverhaulTests`: **24 passed, 0 failed**; Client suite: **103 passed, 0 failed**.
