# AutoMAUI Client — Stage 04 Architecture, Setup, Chat, GHCR & CLI Guide

This document summarizes the Stage 04 client architecture across `AutoMAUI.Client.Core`, `AutoMAUI.Client.Shared`, `AutoMAUI.Client`, `AutoMAUI.Client.Web`, and `AutoMAUI.Client.Cli`.

## 1. Project Reference Graph & Responsibilities

- `AutoMAUI.Client.Core` (`net11.0`): Host-independent application layer (options, contracts, JSON serialization, error normalization, typed Server API clients, connectivity, inference readiness, setup progress models, host capability abstractions, and local bridge client). Independent of MAUI, Blazor, MudBlazor, and Server projects.
- `AutoMAUI.Client.Shared` -> `AutoMAUI.Client.Core`: Shared MudBlazor `9.16.0` Razor UI, pages, layouts, and presentation components.
- `AutoMAUI.Client` -> `AutoMAUI.Client.Shared`, `AutoMAUI.Client.Core`: .NET MAUI Blazor Hybrid host with native `MauiSecureSecretStore` (`SecureStorage.Default`) and `MauiPreferencesSetupProgressStore` (`Preferences.Default`).
- `AutoMAUI.Client.Web` -> `AutoMAUI.Client.Shared`: Standalone Blazor WebAssembly host consuming `Core` transitively; never persists secrets in browser storage.
- `AutoMAUI.Client.Cli` -> `AutoMAUI.Client.Core`: Standalone .NET 11 console host providing browser bridge mode and interactive console workflow agent mode using the exact same Core services.

## 2. Elsa-Aligned Workflow Authoring

`AutoMAUI.Server` uses headless `Elsa.Workflows.Core` `3.11.3` (Elsa Studio is not installed). Workflow authoring (`WorkflowCreate`, `WorkflowEdit`, `WorkflowEditorForm`) fetches the live catalog from `GET /api/v1/workflows/authoring/catalog`, renders a structured Elsa activity sequence table driven by server-declared inputs/outputs/capabilities, validates via `POST /api/v1/workflows/authoring/validate`, and persists via `POST`/`PUT /api/v1/workflows/authoring`. Archiving uses confirmed `PUT /api/workflows/{id}` with `Status = Archived` (no `DELETE /api/workflows/{id}` endpoint exists on the Server).

## 3. Desktop Initial Setup Wizard & Backend Secret Security

- Route: `/setup` (`SetupWizard.razor`).
- Full backend secret configuration and GPU provisioning are enabled only when `IClientHostCapabilities.SupportsDesktopSetup` is `true` (Windows / MacCatalyst MAUI or CLI). WebAssembly and mobile hosts display clear unsupported-operation notices while keeping non-sensitive diagnostics, workflow library, and chat accessible.
- Non-sensitive setup progress is persisted via `ISetupProgressStore` (never secrets).
- Desktop administrative keys use `ISecretStore` (`MauiSecureSecretStore`).
- Backend secrets are submitted write-only to the fail-closed, opt-in Server endpoint `PUT /api/v1/provision/admin/config` (`Provisioning:AdminConfiguration:Enabled=true`, `Provisioning:AdminConfiguration:BootstrapAdminKey`, `X-AutoMAUI-Admin-Key` header, HTTPS required except loopback/opted-in Development). Secrets are kept in server memory only, never persisted in SQLite, never logged, and never returned in responses.
- Future Stage 05 custom action package discovery/installation hooks into `ISetupSectionExtension` (`PackageSetupExtensionPlaceholder`).

## 4. GPU Provisioning, Health Checks & GHCR Docker Publishing

- Supported GPU provisioning providers in Setup & `/instances`: **RunPod**, **Vast.ai**, and **Lambda Cloud**. Google Colab remains supported by the Server but is marked unavailable/skipped for GPU provisioning tests due to exhausted GPU quota.
- Canonical portable inference image: `ghcr.io/remotecodehub/automaui-inference:latest` (validated via `DockerImageReference.TryParse`, overridable per environment/tag).
- Automated CI/CD workflow: `.github/workflows/publish-inference-image.yml` builds `docker/Dockerfile` with Buildx + GitHub Actions cache, validates executables (`llama-server`, `cloudflared`, `AutoMAUI.Server.dll`), confirms no GGUF weights or `.env` files are embedded, tests CPU-only `api` role `/health/live`, publishes on `main` / `workflow_dispatch` using `GITHUB_TOKEN` (never from pull requests), and verifies the pulled GHCR image.

## 5. Operational Inference Chat

- Route: `/inference-chat` (`InferenceChat.razor`).
- Sends bounded test prompts through `POST /api/inference/chat` on `AutoMAUI.Server` (never directly to remote `llama-server` endpoints), displaying active provider, model, readiness state, latency, cancelation, and safe error diagnostics without persisting chat content.

## 6. CLI Usage (`AutoMAUI.Client.Cli`)

### Mode A — Local Browser HTTP Bridge
Start independently on the desktop host:
```powershell
dotnet run --project src/client/AutoMAUI.Client.Cli -- --bridge http://192.168.3.2:5055/
```
- Binds strictly to `127.0.0.1` (never `0.0.0.0`), validates loopback `Host` header (DNS rebinding protection), restricts CORS to explicit trusted browser origins (default `http://localhost:5280`, `https://localhost:7175`), requires the printed `X-AutoMAUI-Bridge-Token` pairing token, enforces a 256 KB body limit, and exposes only allowlisted Core workflow/execution endpoints.
- Connect from WebAssembly via **Server Status** (`/server-status`) -> **Local CLI Browser Bridge** card.

### Mode B — Standalone Console Workflow Agent
```powershell
# Interactive REPL
dotnet run --project src/client/AutoMAUI.Client.Cli -- --server http://192.168.3.2:5055/

# Single non-interactive command
dotnet run --project src/client/AutoMAUI.Client.Cli -- --server http://192.168.3.2:5055/ --command "workflows list"

# Usage help
dotnet run --project src/client/AutoMAUI.Client.Cli -- --help
```
Never pass API keys, tokens, or passwords via CLI arguments (explicitly rejected by `CliArguments.Parse`).
