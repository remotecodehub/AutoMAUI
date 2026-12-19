# AutoMAUI Client — Server API Connectivity (Stage 02)

This document describes the Stage 02 client-side HTTP connectivity layer shared by `AutoMAUI.Client` (.NET MAUI Blazor Hybrid) and `AutoMAUI.Client.Web` (standalone Blazor WebAssembly).

> **Development API Host Rule:** All AutoMAUI Client development hosts must use `http://192.168.3.2:5055/` to communicate with AutoMAUI.Server. Platform-specific localhost aliases must not be used as development defaults.

## Architecture & Dependency Injection

All shared HTTP contracts, serialization, error handling, typed API clients, and connectivity diagnostics live in `AutoMAUI.Client.Shared` with zero server project references and zero MAUI platform dependencies.

Registration is centralized in `ClientServiceCollectionExtensions.AddAutoMauiClientShared(...)`:

- Registers `ServerApiOptions` as a singleton.
- Registers typed `HttpClient` services via `AddHttpClient<TInterface, TImplementation>`:
  - `IServerHealthApiClient` (`ServerHealthApiClient`)
  - `IWorkflowsApiClient` (`WorkflowsApiClient`)
  - `IWorkflowExecutionsApiClient` (`WorkflowExecutionsApiClient`)
- Registers `IServerConnectivityService` (`ServerConnectivityService`) as a scoped service.
- Centralizes JSON serialization in `ServerApiJson.DefaultOptions` (`JsonSerializerDefaults.Web` + `JsonStringEnumConverter`), matching `AutoMAUI.Server`.

## Environment-Specific Configuration

All development hosts (MAUI Windows, Android emulator, Blazor WebAssembly, and future development hosts) resolve to the same development API address: `http://192.168.3.2:5055/`.

Never use `localhost`, `127.0.0.1`, `10.0.2.2`, or `0.0.0.0` as development client API addresses, and never store credentials or secrets in source-controlled configuration.

### Blazor WebAssembly (`AutoMAUI.Client.Web`)

- **Development:** `wwwroot/appsettings.Development.json` sets `"BaseAddress": "http://192.168.3.2:5055/"`. In `Development`, `AutoMAUI.Server` enables a development-only CORS policy (`AutoMauiDevelopmentWasm`) permitting `http://localhost:5280` and `https://localhost:7175` with the required HTTP methods (`GET`, `POST`, `PUT`, `OPTIONS`) and headers (`Accept`, `Content-Type`) without wildcard origins or credentials. Production CORS remains completely separate.
- **Production:** `wwwroot/appsettings.json` leaves `ServerApi:BaseAddress` empty by default so the development LAN address is never inherited. When empty, `Program.cs` falls back to `builder.HostEnvironment.BaseAddress` (same-origin deployment). Cross-origin deployments can set an explicit HTTPS URL in `wwwroot/appsettings.json`.

### .NET MAUI Hybrid (`AutoMAUI.Client`)

- **Development:** `Resources/Raw/appsettings.Development.json` sets `"BaseAddress": "http://192.168.3.2:5055/"` for all platforms (Windows, Android emulator, and other development targets) without platform-specific localhost aliasing. In `Debug` builds on Android, `MainApplication` enables `UsesCleartextTraffic = true` so the Android HTTP stack can reach the development HTTP endpoint; `Release` builds remain HTTPS-only.
- **Production:** `Resources/Raw/appsettings.json` leaves `ServerApi:BaseAddress` empty by default and never inherits the development LAN address. Production deployments supply the target HTTPS server URL via deployment packaging or the `AUTOMAUICLIENT_SERVERAPI_BASEADDRESS` environment variable.

## Server Development Binding (LAN)

Start `AutoMAUI.Server` bound to all interfaces so desktop, WebAssembly, and Android emulator/device clients can reach it over the LAN address:

```powershell
dotnet run --project src/server/AutoMAUI.Server --urls "http://0.0.0.0:5055"
```

Important notes:

- `0.0.0.0` instructs Kestrel to listen on all available network interfaces; it is exclusively a server-side listening address and is rejected by `ServerApiOptions` if configured as a client API address.
- Client applications must connect to `http://192.168.3.2:5055/`, never `http://0.0.0.0:5055/`.
- The development workstation must retain the expected LAN IPv4 address (`192.168.3.2`).
- Windows Firewall must permit inbound TCP traffic on port `5055` for the **Private** network profile.

## Established Server Contracts Consumed

- **Health:** `GET /health/live`, `GET /health/ready`
- **Workflows:** `GET /api/workflows`, `GET /api/workflows/{id}`, `POST /api/workflows`, `PUT /api/workflows/{id}`, `GET /api/workflows/{id}/revisions`, `POST /api/workflows/validate`
- **Workflow executions:** `POST /api/workflows/{id}/executions`, `POST /api/workflows/{id}/revisions/{revisionId}/executions`, `GET /api/workflows/{id}/executions`, `GET /api/executions/{executionId}`, `POST /api/executions/{executionId}/cancel`

Inference warm-up, inference status, and conversational workflow generation are intentionally excluded from Stage 02.

## Error Handling & Resilience

All typed clients return `ApiResult<T>` rather than throwing on expected failures or silently returning empty payloads. `ServerApiHttpExecutor` enforces:

- Base address validation (rejects missing/invalid URLs, embedded credentials, and `0.0.0.0`).
- Per-request timeouts via linked `CancellationTokenSource`, distinguishing caller cancellation (`ApiErrorKind.Canceled`) from request timeout (`ApiErrorKind.Timeout`).
- RFC 9457 Problem Details & Validation Problem Details parsing (preserving `ValidationErrors` and `TraceId`).
- Safe status classification for `400`, `401`, `403`, `404`, `409`, `500`, `503`, malformed JSON (`InvalidResponse`), `ConnectionRefused`, and `NetworkUnavailable`.
- Raw server exception messages and stack traces are never exposed to end users on `5xx` responses.

## Server Connectivity Status Surface

The shared `/server-status` page (`Pages/ServerStatus.razor`) uses MudBlazor to display:

- Credential-free configured server address and active timeouts.
- Current connectivity state (`Connected`, `Checking`, `Degraded`, `Unavailable`, `Timed out`, `Not configured`, `Error`).
- Last successful check and last attempt timestamps.
- Loading, empty/not-configured, timeout, and error states with safe user messages and optional Trace ID correlation.
- Structured `/health/live` and `/health/ready` probe details.
- Manual on-demand **Check connectivity** / **Retry** action with no background polling or heartbeat loops.

## Known Limitations (Stage 02)

- Cross-origin browser calls from `AutoMAUI.Client.Web` to `http://192.168.3.2:5055/` require server-side CORS configuration or a same-origin reverse proxy.
- If the development workstation's LAN IP changes from `192.168.3.2`, update the development configuration files or override via `AUTOMAUICLIENT_SERVERAPI_BASEADDRESS`.
- Workflow authoring, inference warm-up, approval, and execution monitoring UI screens belong to Stages 03–07.
