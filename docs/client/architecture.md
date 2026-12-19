# AutoMAUI Client Architecture (Stage 01)

This document describes the Stage 01 client foundation for AutoMAUI, built on .NET 11 with **.NET MAUI Blazor Hybrid**, **standalone Blazor WebAssembly**, and **MudBlazor `9.16.0`**.

## Project Responsibilities

The client solution uses the `maui-blazor-web` three-project structure and enforces strict reference boundaries:

- **`src/client/AutoMAUI.Client`** (.NET MAUI Blazor Hybrid host)
  - Bootstraps the native .NET MAUI application (`MauiProgram.cs`, `App.xaml.cs`, `MainPage.xaml`).
  - Hosts `AutoMAUI.Client.Shared.Routes` inside `BlazorWebView` using `SafeAreaEdges="Container"` and stable `AutomationId` metadata.
  - Provides native platform implementations (such as `FormFactor`) behind shared abstractions.
  - Registers MAUI DevFlow (`Microsoft.Maui.DevFlow.Agent` and `Microsoft.Maui.DevFlow.Blazor`) exclusively in `Debug` builds.
  - References only `AutoMAUI.Client.Shared`.

- **`src/client/AutoMAUI.Client.Shared`** (Shared Razor Class Library)
  - Single source of truth for pages (`Pages/`), layouts (`Layout/`), reusable presentation components (`Components/`), MudBlazor theming (`Theming/`), navigation catalog (`Services/`), and shared DI composition (`DependencyInjection/`).
  - Remains completely independent of MAUI platform APIs and server projects.

- **`src/client/AutoMAUI.Client.Web`** (Standalone Blazor WebAssembly host)
  - Provides the browser WebAssembly entry point (`Program.cs`, `wwwroot/index.html`).
  - Renders the exact same `AutoMAUI.Client.Shared.Routes` component tree without duplicating pages or layouts.
  - Supplies browser-specific `IFormFactor` metadata.
  - References only `AutoMAUI.Client.Shared`.

## MudBlazor Configuration & UI Foundation

- **Package version:** `MudBlazor` `9.16.0` across all three client projects.
- **Service registration:** Centralized in `ClientServiceCollectionExtensions.AddAutoMauiClientShared(...)`, which registers `ClientAppOptions`, `INavigationCatalog`, `IThemeStateService`, and `AddMudServices(...)`.
- **Theming:** `AutoMauiTheme.Create()` defines cohesive light and dark palettes, typography, and layout dimensions. `MainLayout.razor` wires `MudThemeProvider`, `MudPopoverProvider`, `MudDialogProvider`, and `MudSnackbarProvider`, detects system dark mode on first render, and exposes a theme toggle in the app bar.
- **Responsive shell:** Uses `MudLayout`, `MudAppBar`, `MudDrawer` (`DrawerVariant.Responsive`, `Breakpoint.Md`, `ClipMode.Always`), and `MudMainContent` wrapped in an `ErrorBoundary`.
- **Reusable state components:** `PageHeader`, `LoadingState`, `EmptyState`, and `ErrorState` provide accessible, standardized UI feedback states for current and upcoming stages.

## Supported Target Frameworks

- `AutoMAUI.Client.Shared`: `net11.0`
- `AutoMAUI.Client.Web`: `net11.0` (Blazor WebAssembly)
- `AutoMAUI.Client`:
  - `net11.0-android`
  - `net11.0-ios` (non-Linux build hosts)
  - `net11.0-maccatalyst` (non-Linux build hosts)
  - `net11.0-windows10.0.19041.0` (Windows build hosts)

## Development, Build, and Test Commands

```bash
# Restore the full solution
dotnet restore AutoMAUI.slnx

# Build the standalone Blazor WebAssembly host
dotnet build src/client/AutoMAUI.Client.Web/AutoMAUI.Client.Web.csproj

# Build the MAUI host for Windows (on Windows)
dotnet build src/client/AutoMAUI.Client/AutoMAUI.Client.csproj -f net11.0-windows10.0.19041.0

# Build the MAUI host for Android
dotnet build src/client/AutoMAUI.Client/AutoMAUI.Client.csproj -f net11.0-android

# Run offline client unit and component tests
dotnet test tests/client/AutoMAUI.Client.Tests/AutoMAUI.Client.Tests.csproj
```

## Remaining Limitations (Stage 01)

- No backend API connectivity, workflow persistence, AI proposal generation, approval, or execution monitoring is implemented in Stage 01 (scheduled for Stages 02–07).
- iOS and Mac Catalyst targets require a macOS build host/Xcode toolchain for full compilation and runtime validation.
- Android device-test scaffolding (.NET 11 MAUI test template) and Windows Appium UI automation remain to be added in a subsequent stage.
