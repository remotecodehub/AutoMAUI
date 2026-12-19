# AutoMAUI Agent Instructions

## Project purpose
AutoMAUI is a workflow-automation platform. The server exposes an ASP.NET Core REST API, uses Elsa Workflows for deterministic workflow execution, and can use local or remotely hosted GGUF inference to produce structured workflow proposals. Native MAUI and Web clients share Razor UI.

## Repository language
All repository-authored content must be written in English (en-US): source comments, XML documentation, identifiers where applicable, UI text, validation messages, tests, logs, Markdown, roadmaps, and configuration descriptions. User-facing conversation may use another language.

## Solution and project boundaries
Use the existing .NET 11 SDK (`11.0.100`) and `AutoMAUI.slnx`. Do not add production projects or restructure the solution without explicit authorization.

Client projects:
- `src/client/AutoMAUI.Client`
- `src/client/AutoMAUI.Client.Shared`
- `src/client/AutoMAUI.Client.Web`

Server projects:
- `src/server/AutoMAUI.Server`
- `src/server/AutoMAUI.Server.Application`
- `src/server/AutoMAUI.Server.Composition`
- `src/server/AutoMAUI.Server.Domain`
- `src/server/AutoMAUI.Server.Infrastructure`

Allowed project references only:
- `AutoMAUI.Client -> AutoMAUI.Client.Shared`
- `AutoMAUI.Client.Web -> AutoMAUI.Client.Shared`
- `AutoMAUI.Server -> AutoMAUI.Server.Application`
- `AutoMAUI.Server -> AutoMAUI.Server.Composition`
- `AutoMAUI.Server.Application -> AutoMAUI.Server.Domain`
- `AutoMAUI.Server.Infrastructure -> AutoMAUI.Server.Domain`
- `AutoMAUI.Server.Infrastructure -> AutoMAUI.Server.Application`
- `AutoMAUI.Server.Composition -> AutoMAUI.Server.Application`
- `AutoMAUI.Server.Composition -> AutoMAUI.Server.Infrastructure`

No other project references are permitted. Domain remains dependency-free.

## Architecture and implementation
- Keep the MVP small; prefer vertical slices and feature-oriented organization.
- Keep Domain independent of infrastructure and frameworks.
- Application owns use cases and ports; Infrastructure owns technical adapters and persistence; Composition owns dependency injection; Server is the HTTP host.
- The client communicates with the server over HTTP/real-time protocols, never through server project references.
- Use async/await correctly, propagate cancellation, validate inputs at boundaries, and avoid blocking calls.
- Prefer primary constructors, file-scoped namespaces, collection expressions, and one type per `.cs` file when appropriate.
- Use lazy initialization for expensive resources, especially inference runtimes and model loading.
- Add XML documentation for all API-visible and non-public types and members, including private, internal, and protected members.
- Use MudBlazor `9.16.0` for shared UI. Use the `mudblazor` MCP when available and the MAUI DevFlow MCP/skills for client work.
- Elsa is the workflow runtime. LLM output is untrusted structured proposal data, never executable code.

## Inference, Google Colab, and warm-up
- GGUF inference must be accessed through an Application-owned abstraction/port; do not couple use cases or clients to `llama.cpp`, LLamaSharp, Google APIs, or Colab-specific SDKs.
- Google Colab may be used as an optional, experimental GGUF inference environment. It is not a guaranteed production host and must not be represented as continuously available.
- A personal Colab runtime is temporary and session-bound. When it is terminated, its notebook process and any HTTP inference endpoint disappear. Do not assume that an external request can start or awaken a terminated personal Colab runtime through a supported API.
- The client may request inference warm-up once during application startup. This is preparation for expected near-term use, not a keep-alive mechanism and not a periodic heartbeat. Do not send repeated requests merely to prevent runtime suspension.
- Warm-up is best-effort and non-blocking for application startup. It must not prevent navigation or normal non-AI functionality. The server reports states such as `Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, and `Failed`; exact names may evolve with the established contract.
- Repeated warm-up requests must be idempotent. Do not start duplicate loads. Apply cancellation, timeouts, concurrency limits, and safe error reporting.
- If the Colab runtime is absent or terminated, report the inference provider as unavailable; do not claim that warm-up can revive it. A user must establish/reconnect the notebook runtime using a supported interactive flow before it can serve requests.
- Do not introduce Colab credentials, notebook automation, browser automation, or remote runtime-control workarounds without explicit approval and a documented compliance review.
- Model files and runtime state in Colab are ephemeral unless explicitly persisted elsewhere. Do not treat the notebook filesystem as durable model or application storage.
- Do not make normal builds or tests download GGUF files, allocate GPUs, or require an active Colab session.

## Security
- LLM output is untrusted. Validate schema, activity identifiers, arguments, constraints, and policy before saving or executing a proposal.
- Require explicit user approval before persisting/executing an AI-generated workflow.
- Never allow generated workflows arbitrary shell/process execution, unrestricted filesystem access, arbitrary network access, or direct database access.
- Keep secrets out of source control and logs. Use configuration/environment secret injection appropriate to the deployment.
- Bound model input/output, execution time, memory/resource use, and concurrent requests.

## Roadmaps
The canonical roadmaps are:
- Client: `src/client/ROADMAP.md`
- Server: `src/server/ROADMAP.md`

Do not create duplicate root-level roadmaps. Update the relevant roadmap only when the stage's implementation and validation evidence justify its status. Status markers:
- `[x]` completed and validated
- `[~]` partial, in progress, or blocked
- `[ ]` not started

Roadmaps are staged plans with goals, checklists, scope boundaries, and validation criteria. Do not mark work complete based only on code inspection or an agent's assertion.

## Testing and validation
- Server tests belong under `tests/server/` and should include appropriate unit, integration, and end-to-end coverage.
- Unit tests must not require GGUF downloads, GPU hardware, external network access, or a live Colab session. Use fakes for inference ports.
- Client testing follows the existing approved strategy: Android with the .NET 11 MAUI test template and Windows with Appium. Do not add iOS, MacCatalyst, browser, or other TFM test targets without authorization.
- Validate the narrowest relevant tests first, then build/test the solution as appropriate. Report commands, results, skipped tests, and environmental blockers accurately.
- Review `git status`, diffs, project references, and generated artifacts after implementation.

## Agent workflow and Git safety
1. Read this file and the applicable nested `AGENTS.md`.
2. Inspect the current solution, branch, working tree, and relevant roadmap before editing.
3. Make the smallest coherent change and preserve existing contracts.
4. Run relevant validation and inspect the final diff.
5. Report changed files, validation evidence, and remaining risks.
6. Never commit, push, update remote refs, create pull requests, change issue state, or dispatch remote workflows unless the user explicitly authorizes that exact action.
