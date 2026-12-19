# Server Agent Instructions

## Projects and responsibilities
The server consists only of these existing projects:
- `AutoMAUI.Server`: ASP.NET Core REST host and HTTP contracts.
- `AutoMAUI.Server.Application`: use cases, ports, and orchestration.
- `AutoMAUI.Server.Domain`: dependency-free domain model and rules.
- `AutoMAUI.Server.Infrastructure`: persistence and technical adapters, including Elsa and inference adapters.
- `AutoMAUI.Server.Composition`: dependency injection and application composition.

Allowed references:
- `AutoMAUI.Server -> AutoMAUI.Server.Application`
- `AutoMAUI.Server -> AutoMAUI.Server.Composition`
- `AutoMAUI.Server.Application -> AutoMAUI.Server.Domain`
- `AutoMAUI.Server.Infrastructure -> AutoMAUI.Server.Domain`
- `AutoMAUI.Server.Infrastructure -> AutoMAUI.Server.Application`
- `AutoMAUI.Server.Composition -> AutoMAUI.Server.Application`
- `AutoMAUI.Server.Composition -> AutoMAUI.Server.Infrastructure`

Do not add production projects or other project references. Domain must remain framework- and infrastructure-independent.

## Backend architecture
- Use .NET 11 SDK `11.0.100`.
- Application owns use cases and abstractions/ports. Infrastructure implements adapters. Composition wires dependencies. Server exposes REST endpoints.
- Elsa Workflows is the deterministic workflow execution runtime.
- Keep inference behind an Application-owned abstraction. Infrastructure may provide a local LLamaSharp/GGUF adapter or an HTTP adapter for an OpenAI-compatible `llama.cpp` server.
- Google Colab is an optional experimental hosting environment for a GGUF HTTP inference server, not a required dependency and not a guaranteed production runtime.
- Avoid provider-specific types and Colab SDK/API dependencies in Domain and Application contracts.
- All repository-authored content must be en-US. Add XML documentation for all types and members, including private, internal, and protected members.

## Warm-up and provider lifecycle
- Expose a small server contract for requesting warm-up and querying inference readiness, unless an existing equivalent contract is already present.
- Warm-up is a best-effort preparation request intended to be triggered once by the client at application startup. It is not a keep-alive strategy.
- Warm-up must be asynchronous, idempotent, cancellation-aware, bounded by timeouts, and safe under concurrent/repeated requests. It must not create duplicate model loads or runtime starts.
- Model lifecycle/status should distinguish relevant states such as `Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, and `Failed`. Keep the contract minimal and evolve it only when a concrete provider requires it.
- A personal Google Colab runtime is temporary and session-bound. If the runtime has been terminated, its notebook process and HTTP endpoint no longer exist. There is no supported external API to awaken/start a terminated personal Colab runtime; do not implement or document unsupported notebook automation, browser scripting, or keep-alive workarounds.
- If a Colab runtime is already active and serving requests, the adapter may request model initialization or report readiness through its HTTP endpoint. If it is absent, return `Unavailable` (or equivalent); do not claim that the warm-up endpoint can revive it.
- Do not use repeated health requests, scheduled pings, or background traffic to prevent Colab suspension.
- Colab filesystem and runtime memory are ephemeral. Model download/cache behavior must be explicit; do not treat Colab as durable storage.
- Normal builds and tests must not download models, consume Colab resources, require GPU access, or call external inference services.
- Use fake inference providers for unit tests and opt-in integration tests for a real local/remote GGUF endpoint.

## Workflow and AI safety
- AI produces structured workflow proposals only. Treat all model output as untrusted input.
- Validate schema, activity IDs, arguments, supported capabilities, and safety constraints before saving or executing.
- Require explicit user approval before saving/executing generated proposals.
- Never expose arbitrary shell/process execution, unrestricted filesystem operations, arbitrary network access, or direct database access to generated workflows.
- Apply request/model limits, timeouts, cancellation, concurrency controls, and safe diagnostics. Never log secrets or full sensitive prompts unnecessarily.

## Testing and validation
- Server tests belong under `tests/server/`, with unit, integration, and end-to-end coverage as appropriate.
- Unit tests must use fakes and must not depend on GGUF files, GPUs, Colab, external networks, or cloud credentials.
- Integration tests against `llama.cpp` or Colab must be explicitly opt-in and report environmental prerequisites.
- Validate API behavior for warm-up idempotency, concurrent requests, state transitions, unavailable/terminated Colab runtime, timeout, cancellation, and provider failures.
- Report exact commands and actual results. Do not mark roadmap items complete without evidence.

## Roadmap
The canonical server roadmap is `src/server/ROADMAP.md`. Do not create a duplicate roadmap at the repository root or elsewhere. Update stage status only with implementation and validation evidence.
