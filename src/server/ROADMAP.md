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

- [ ] Document a manual Colab notebook setup that downloads/locates a GGUF model and starts an OpenAI-compatible `llama.cpp` HTTP endpoint while the runtime is active.
- [ ] Configure the server's HTTP inference adapter through environment/configuration; do not place notebook URLs or credentials in source code.
- [ ] Implement `POST` warm-up behavior that requests model initialization from an available provider and returns promptly with an accepted/in-progress state.
- [ ] Implement status retrieval so the client can observe provider/model readiness.
- [ ] Make warm-up idempotent and safe under concurrent requests; repeated requests must not create duplicate model loads.
- [ ] Return `Unavailable` (or equivalent) when the Colab endpoint cannot be reached or the runtime has ended.
- [ ] Document that a terminated personal Colab runtime cannot be started or awakened through a supported external API; a user must reconnect it through the supported interactive Colab experience.
- [ ] Ensure warm-up is not a keep-alive mechanism: no periodic pings, heartbeat, scheduled traffic, or attempts to prevent runtime suspension.
- [ ] Document ephemeral runtime memory/filesystem and explicit model download/cache behavior.
- [ ] Add tests for ready, loading, unavailable/terminated runtime, timeout, cancellation, provider failure, duplicate calls, and concurrency using fakes.

**Scope boundary:** Colab is optional and experimental. Do not automate notebook/browser login, bypass session limits, or make Colab a required production dependency. Do not assume Colab Enterprise is included in the personal Colab free tier.

## Stage 07 — Natural-language workflow proposals

**Goal:** Convert user intent into validated structured workflow proposals.

- [ ] Build prompts and schemas from the supported activity catalog.
- [ ] Generate structured proposals through the Application inference port.
- [ ] Strictly validate schema, activity identifiers, arguments, and policy constraints.
- [ ] Return actionable validation diagnostics for invalid proposals.
- [ ] Require explicit user approval before saving or executing a proposal.
- [ ] Add tests for malformed, unsupported, and malicious model output.

## Stage 08 — Execution visibility and operational behavior

**Goal:** Expose execution progress and recoverable operational state.

- [ ] Expose execution status, history, timestamps, results, and safe diagnostics.
- [ ] Use polling initially unless a real-time transport is justified by measured requirements.
- [ ] Support correlation IDs and state recovery after API process restarts where persistence permits.
- [ ] Add end-to-end coverage for propose, approve, save, execute, and inspect.
- [ ] Ensure inference unavailability does not prevent non-AI workflow operations.

## Stage 09 — MVP hardening and deployment readiness

**Goal:** Prepare the smallest viable server deployment.

- [ ] Review authentication/authorization requirements for the MVP deployment.
- [ ] Apply request limits, resource limits, timeouts, secret handling, and safe logging.
- [ ] Document container build/run configuration and environment variables.
- [ ] Validate database migrations, persistence, restart behavior, and interrupted execution recovery.
- [ ] Document that inference may be unavailable when an optional Colab runtime is disconnected.
- [ ] Run all applicable unit, integration, and end-to-end tests; record skipped tests and external prerequisites.
- [ ] Record deployment and operational limitations accurately.

**MVP exit criteria:** The client can create and validate a workflow, persist it, obtain a structured AI proposal when an inference provider is available, require explicit approval, start an Elsa execution, and retrieve its status/result. Server startup and non-AI features remain functional without a GGUF model or active Colab runtime. Colab warm-up is best-effort and never represented as a way to revive a terminated personal runtime.
