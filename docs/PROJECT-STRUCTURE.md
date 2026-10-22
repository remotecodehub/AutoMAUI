# Project Structure

This document records the repository structure and project layout for AutoMAUI. Responsibilities and dependency direction are strictly enforced.

## Repository Layout

```text
AutoMAUI/
├── .github/
│   └── workflows/
│       └── build-test.yml            # CI build and test workflow
├── automaui.spec.v0.json
├── AutoMAUI.slnx                     # Solution file
├── docs/
│   ├── ARCHITECTURE.md
│   ├── AUTOMATION-FORMAT.md
│   ├── DEVELOPMENT.md
│   └── PROJECT-STRUCTURE.md
├── scripts/
│   ├── build-test.ps1                # Local build & test script (PowerShell)
│   └── build-test.sh                 # Local build & test script (Bash)
├── src/
│   ├── AutoCore/                     # [IMPLEMENTED] Shared domain contracts & diagnostics
│   ├── AutoSerialization/            # [IMPLEMENTED] ZIP packaging, validation, extraction
│   ├── AutoRuntime/                  # [PLANNED] Execution runtime & scheduling
│   ├── AutoPackages.Abstractions/    # [PLANNED] NuGet service package registry abstractions for distribution
|   ├── AutoPackages/                 # [PLANNED] NuGet service package registry
│   ├── AutoReporting/                # [PLANNED] Result reporting
│   ├── AutoSharp/                    # [PLANNED] CLI runner
│   └── AutoMAUI/                     # [PLANNED] MAUI Blazor Hybrid IDE components
└── tests/
    └── AutoSerialization.Tests/      # [IMPLEMENTED] xUnit.v3 unit & integration tests
```

## Component Status and Responsibilities

### Implemented Components (Issue #1)

- **`AutoCore`** (`src/AutoCore/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Core shared contracts, diagnostic codes (`DiagnosticCodes`), diagnostic severity and records (`PackageDiagnostic`), validation results (`PackageValidationResult`), and package format version definitions (`PackageFormatVersion`).
  - Dependencies: None (zero external dependencies).
- **`AutoSerialization`** (`src/AutoSerialization/`)
  - Target Framework: `net10.0`.
  - Responsibilities: ZIP archive creation (`AutomationPackageBuilder`), archive inspection (`AutomationPackageReader`), package validation (`AutomationPackageValidator`), path normalization and traversal defense (`PackagePathHelper`), safe extraction (`AutomationPackageExtractor`), and unified facade (`AutomationPackageService`).
  - Dependencies: References `AutoCore`. Built-in `System.IO.Compression` and `System.Text.Json`.
- **`AutoSerialization.Tests`** (`tests/AutoSerialization.Tests/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Unit and behavioral tests for packaging, path safety, manifest validation, resource limits, deterministic archives, cancellation, and safe extraction.
  - Test Stack: `xunit.v3` with Microsoft.Testing.Platform runner and `NSubstitute` for mocking.

### Planned Components (Subsequent Issues)

- **`AutoRuntime`** — execution engine, variables, execution context, scheduling, cancellation, timeouts, and invocation of registered services.
- **`AutoPackages`** — NuGet feed integration, service package discovery and restore, marker validation, service registry, and package loading lifecycle.
- **`AutoReporting`** — report renderers for console, Markdown, JSON, and CI-oriented formats.
- **`AutoSharp`** — CLI host and command parsing; composes the shared projects and exposes validation/execution commands.
- **`AutoMAUI.*`** — IDE-facing projects (.NET MAUI Blazor Hybrid host, package browser, designer, graph renderer, and repository manager).

## Dependency Direction

- `AutoCore` is the lowest-level shared contract/model project.
- `AutoSerialization` depends on `AutoCore`.
- `AutoPackages` depends on `AutoCore`.
- `AutoRuntime` depends on `AutoCore`.
- `AutoReporting` consumes execution result contracts from `AutoCore`.
- `AutoSharp` composes the runtime, package system, serialization, and reporting.
- `AutoMAUI` projects may consume shared contracts and invoke AutoSharp, but shared runtime projects must never reference AutoMAUI projects.
- UI frameworks (MAUI, MudBlazor, Cytoscape) must never be referenced by `AutoCore` or `AutoSerialization`.


## Public service SDK and plugin authoring

Issue #17 introduces a separately versioned public NuGet package for service authors (working name: `AutoSharp.Service.Abstractions`) and an official starter project/template. The SDK is the single source of truth for service interfaces, the explicit service marker/metadata, capability descriptors, and service-facing context abstractions. It must remain independent of the UI and private runtime implementation projects.

Planned ownership boundaries:
- **Public SDK / starter:** Issue #17; plugin authors compile against this package and build their own NuGet service packages.
- **Service package format and validation:** Issue #7; consumes the SDK contract and rejects ordinary/incompatible NuGet packages.
- **Feed discovery, restore, cache, load and registration:** Issue #8.
- **Automation dependency declaration:** Issue #2; records runtime plugin dependencies, not a redundant build-time reference to the SDK.
- **Execution and invocation:** Issues #12 and #13; runtime implementations are injected and never exposed as required plugin compile-time dependencies.

Do not add SDK contracts directly to AutoMAUI UI projects or define a second service marker/base class inside AutoPackages.
