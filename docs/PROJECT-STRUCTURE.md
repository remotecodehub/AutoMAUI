# Project Structure

This document records the agreed starting structure for the AutoMAUI repository. Names may evolve as implementation issues are completed, but responsibilities and dependency direction must remain explicit.

```text
AutoMAUI/
├── automaui.spec.v0.json
├── docs/
│   ├── ARCHITECTURE.md
│   ├── AUTOMATION-FORMAT.md
│   ├── DEVELOPMENT.md
│   └── PROJECT-STRUCTURE.md
├── scripts/
├── src/
│   ├── AutoMAUI/
│   │   ├── AutoMAUI.Core/
│   │   ├── AutoMAUI.PackageBrowser/
│   │   ├── AutoMAUI.Designer/
│   │   ├── AutoMAUI.Repository/
│   │   ├── AutoMAUI.Execution/
│   │   └── AutoMAUI.App/
│   ├── AutoSharp/
│   ├── AutoCore/
│   ├── AutoRuntime/
│   ├── AutoPackages/
│   ├── AutoSerialization/
│   └── AutoReporting/
└── tests/
```

## Project responsibilities

### Shared runtime projects

- **AutoCore** — canonical automation domain model, graph, nodes, edges, type system, expressions, and service/execution contracts. Keep it independent of UI and CI providers.
- **AutoRuntime** — execution engine, variables, execution context, scheduling, cancellation, timeouts, and invocation of registered services.
- **AutoPackages** — NuGet feed integration, service package discovery and restore, marker validation, service registry, and package loading lifecycle.
- **AutoSerialization** — ZIP layout, `index.json`, graph serialization, schema validation, and format compatibility.
- **AutoReporting** — report renderers for console, Markdown, JSON, and CI-oriented formats.
- **AutoSharp** — CLI host and command parsing; composes the shared projects and exposes validation/execution commands.

### AutoMAUI projects

- **AutoMAUI.Core** — IDE-facing application state and use-case contracts; it must not duplicate the canonical runtime model.
- **AutoMAUI.PackageBrowser** — configured feeds, package search, filtering for packages marked as AutoSharp service packages, installation, and package metadata presentation.
- **AutoMAUI.Designer** — graph editing state and Cytoscape integration. Cytoscape models are projections of the canonical graph, not the persisted source of truth.
- **AutoMAUI.Repository** — repository lifecycle, local paths, ZIP import/export, Git integration, and repository-scoped logs.
- **AutoMAUI.Execution** — orchestration of AutoSharp runs and presentation-facing mapping of execution state/results.
- **AutoMAUI.App** — .NET MAUI Blazor Hybrid host, routing, dependency injection composition, MudBlazor UI, and platform-specific integration.

## Dependency direction

- AutoCore is the lowest-level shared contract/model project.
- AutoSerialization depends on AutoCore.
- AutoPackages depends on AutoCore and the service contract/metadata it defines.
- AutoRuntime depends on AutoCore and uses AutoPackages through abstractions or composition.
- AutoReporting consumes execution result contracts from AutoCore or a dedicated stable contracts namespace.
- AutoSharp composes the runtime, package system, serialization, and reporting.
- AutoMAUI projects may consume shared contracts and invoke AutoSharp, but shared runtime projects must never reference AutoMAUI projects.
- Only the app host should own platform-specific MAUI composition. Avoid dependency cycles.

## Tests

Organize tests by behavior and project boundary, for example:

```text
tests/
├── AutoCore.Tests/
├── AutoSerialization.Tests/
├── AutoPackages.Tests/
├── AutoRuntime.Tests/
├── AutoReporting.Tests/
├── AutoSharp.Tests/
└── AutoMAUI/
    ├── AutoMAUI.Core.Tests/
    ├── AutoMAUI.Designer.Tests/
    └── AutoMAUI.IntegrationTests/
```

Choose test frameworks and platform targets based on the actual repository toolchain. Core graph, serialization, validation, and runtime behavior should be testable without launching the MAUI UI or requiring a cloud CI provider.

## Implementation guidance

Start with contracts and the ZIP/index format, then build a minimal end-to-end vertical slice before expanding the designer or service catalog. Keep project references explicit and enforce the dependency direction in code review and automated builds.
