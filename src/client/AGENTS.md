# Client Agent Instructions

## Projects and responsibilities
The client consists only of these existing projects:
- `AutoMAUI.Client`: native .NET MAUI host and platform startup.
- `AutoMAUI.Client.Shared`: shared Razor UI, pages, layouts, and client-side presentation services.
- `AutoMAUI.Client.Web`: Web host for the shared UI.

Allowed references:
- `AutoMAUI.Client -> AutoMAUI.Client.Shared`
- `AutoMAUI.Client.Web -> AutoMAUI.Client.Shared`

Do not add production projects or references to server projects. Communicate with the backend through HTTP or an explicitly established real-time contract.

## Development API Host Rule
> Development API Host Rule: All AutoMAUI Client development hosts must use `http://192.168.3.2:5055/` to communicate with AutoMAUI.Server. Platform-specific localhost aliases must not be used as development defaults.

- Never configure `localhost`, `127.0.0.1`, `10.0.2.2`, or `0.0.0.0` as client development API base addresses.
- `0.0.0.0` is strictly a server listening address (`dotnet run --project src/server/AutoMAUI.Server --urls "http://0.0.0.0:5055"`), never a client target URL.
- Keep production configuration (`appsettings.json`) independent of the development LAN address.

## UI and implementation
- Use .NET 11 SDK `11.0.100`.
- Use MudBlazor `9.16.0`; use the `mudblazor` MCP when available.
- Use the MAUI DevFlow MCP and its relevant skills: accessibility, app architecture, current APIs, debugging, onboarding, session review, project structure, UI patterns, and unit testing.
- Keep shared UI in `AutoMAUI.Client.Shared`; native startup/platform code belongs in `AutoMAUI.Client`; Web hosting belongs in `AutoMAUI.Client.Web`.
- Keep the existing root `Pages/` and `Layout/` organization in the shared Razor project. Do not introduce an MVVM folder structure unless explicitly requested.
- Use accessible, responsive components and handle loading, empty, error, offline, and reconnecting states.
- All repository content must be en-US, including UI labels, validation messages, comments, tests, and Markdown.
- Add XML documentation for all types and members, including private, internal, and protected members.

## Inference warm-up behavior
- The client must not know about Google Colab, notebook URLs, GGUF paths, `llama.cpp`, LLamaSharp, or provider credentials.
- During application startup, the client may make one best-effort request to the server's inference warm-up endpoint, using the established typed API service.
- Warm-up must run asynchronously and must not block app startup, first render, navigation, login-independent screens, or non-AI functionality.
- Do not implement a keep-alive, heartbeat, timer, repeated polling loop intended to prevent suspension, or periodic warm-up.
- Treat warm-up as a preparation hint. The user may reach an AI feature before the model is ready; the UI must display a meaningful preparing/unavailable state and allow retry where appropriate.
- Query the server's inference status when needed by an AI workflow or status view. Avoid aggressive polling; use bounded polling only while an explicit warm-up or inference operation is in progress.
- Handle `Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, and `Failed` (or the equivalent server contract) without assuming every provider can be started remotely.
- A terminated personal Google Colab runtime cannot be awakened through a supported external API. The UI must not imply otherwise; show the provider as unavailable and explain that the runtime needs to be reconnected through its supported interactive flow.
- Duplicate startup notifications or app resume events must not cause concurrent duplicate warm-up operations. Server-side idempotency remains authoritative.

## Testing
- Test Android using the approved .NET 11 MAUI test template and Windows using Appium.
- Do not add iOS, MacCatalyst, browser, or other TFM test targets without explicit authorization.
- Cover warm-up request dispatch, non-blocking startup, duplicate invocation handling, unavailable provider behavior, and status rendering using fakes; tests must not require a live Colab runtime or real GGUF model.
- Build/run the Web host as appropriate, but do not introduce browser tests unless authorized.
- Record actual validation results; do not claim platform validation that was not run.

## Roadmap
The canonical client roadmap is `src/client/ROADMAP.md`. Do not create a duplicate roadmap at the repository root or elsewhere. Update stage status only with implementation and validation evidence.
