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
│   ├── CONCURRENCY-AND-FILESYSTEM-RACES.md
│   ├── DEVELOPMENT.md
│   ├── PLUGIN-AUTHORING.md
│   ├── PROJECT-STRUCTURE.md
│   ├── ROADMAP.md                 # Issue-order index only
│   └── ROADMAP@<issue-number>.md  # Per-issue checklist
├── samples/
│   └── SampleTextService/            # [IMPLEMENTED] Separately built sample service plugin
├── scripts/
│   ├── build-test.ps1                # Local build & test script (PowerShell)
│   └── build-test.sh                 # Local build & test script (Bash)
├── src/
│   ├── AutoCore/                     # [IMPLEMENTED] Shared domain contracts & diagnostics
│   ├── AutoPackages/                 # [IMPLEMENTED] NuGet service package inspection & contract validation
│   ├── AutoPackages.Abstractions/    # [IMPLEMENTED] Public service SDK & plugin authoring abstractions
│   ├── AutoSerialization/            # [IMPLEMENTED] ZIP packaging, validation, extraction
│   ├── AutoRuntime/                  # [PLANNED] Execution runtime & scheduling
│   ├── AutoReporting/                # [PLANNED] Result reporting
│   ├── AutoSharp/                    # [PLANNED] CLI runner
│   └── AutoMAUI/                     # [PLANNED] MAUI Blazor Hybrid IDE components
├── templates/
│   └── AutoPackages.ServiceStarter/  # [IMPLEMENTED] Official starter project & dotnet new template
└── tests/
    ├── AutoPackages.Tests/           # [IMPLEMENTED] Service package inspection & validation tests
    ├── AutoPackages.Abstractions.Tests/ # [IMPLEMENTED] Contract, packaging, and independence tests
    └── AutoSerialization.Tests/      # [IMPLEMENTED] xUnit.v3 unit & integration tests
```

## Application data layout and persistence (Issue #6 — Storage)

The following layout is authoritative for local AutoMAUI application data. It is not the source tree of an automation and must not be treated as a workspace:

```text
$HOME/.automaui/
├── PROJECTS/
│   ├── MY_AUTOMATION/
│   └── ANOTHER/
├── CONFIGURATION/
│   ├── .VOL/
│   └── SECRETS/
│       └── .VOL/
├── USERS/
│   └── .VOL/
└── ENVIRONMENTS/
    └── .VOL/
```

- Project directories are logical identifiers only; do not initialize Git or materialize automation source/assets there.
- MongoDB and GridFS persist automation metadata and asset bytes through the MongoDB .NET SDK/driver.
- Configuration, users and environments use relational persistence behind application-owned contracts.
- Secrets reuse Issue #5's provider abstraction. Dockerized local HashiCorp Vault persists beneath `CONFIGURATION/SECRETS/.VOL`; cloud Vault is configurable.
- DEV uses local Docker services. AUTOMATION can use local Docker-hosted or cloud endpoints.
- `.VOL` directories are service-owned container persistence mount points, not general application file stores.
- ZIPs are generated on demand from storage and are not canonical persistence.
- Git-based versioning/history is explicitly deferred; do not add repositories, branches, commits, checkouts, snapshots or rollback.

The current file-based `AutomationPackageBuilder` / workspace validation path is a transitional implementation detail, not the target architecture for Issue #6. Storage integration must introduce provider-backed package generation without a persistent project workspace.

## Component Status and Responsibilities

### Implemented Components (Issue #1, Issue #2, Issue #3, Issue #7, Issue #9, Issue #10, Issue #11, Issue #16, and Issue #17)

- **`AutoCore`** (`src/AutoCore/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Core shared contracts, diagnostic codes (`DiagnosticCodes`), diagnostic severity and records (`PackageDiagnostic`), validation results (`PackageValidationResult`), package format version definitions (`PackageFormatVersion`), and the coverage quality gate evaluator (`CoverageQualityGate`).
  - Dependencies: None (zero external dependencies).
- **`AutoPackages.Abstractions`** (`src/AutoPackages.Abstractions/`)
  - Target Framework: `net10.0`.
  - Package ID: `AutoPackages.Abstractions`.
  - Responsibilities: Public SDK and contract definitions for third-party service plugins. Defines the explicit service marker (`[AutoSharpService]`), action and property attributes (`[AutoSharpAction]`, `[AutoSharpParameter]`, `[AutoSharpOutput]`, `[AutoSharpProperty]`), capability descriptors, platform-independent type descriptors (`PublicTypeDescriptor`), service-facing execution context interfaces (`IServiceExecutionContext`), service contract versioning (`ServiceContractVersion`), and deterministic contract validation (`ServiceContractValidator`).
  - Dependencies: Zero project dependencies; independent of private runtime and UI assemblies.
- **`AutoPackages`** (`src/AutoPackages/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Service package format validation and static inspection (Issue #7). Recognizes, inspects, and validates NuGet service packages (`.nupkg`) without executing plugin code; parses `.nuspec` manifests, enforces package identity/version naming rules, verifies target framework compatibility (`net10.0`), validates declared dependencies, and statically inspects compiled assemblies via ECMA-335 metadata (`PEReader`/`MetadataReader`) to extract `ServiceDescriptor` models and enforce service contract compliance via `ServiceContractValidator`. Distinguishes ordinary NuGet packages (`NotAServicePackage`) from invalid or incompatible service packages.
  - Dependencies: `AutoCore`, `AutoPackages.Abstractions`.
- **`AutoSerialization`** (`src/AutoSerialization/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Automation manifest domain models and JSON schema (`AutomationManifest`, `index.schema.v0.1.json`), automation script models and schema (`AutomationScriptDocument`, `script.json`, Issue #3), canonical platform-independent automation graph models and schema (`AutomationGraphDocument`, `graph.json`, Issue #9), platform-independent automation type system models, compatibility/conversion evaluator, schema evolution evaluator, declarative type registry, and JSON schema (`AutomationTypeDescriptor`, `StructuredTypeDescriptor`, `AutomationTypeCompatibility`, `TypeSchemaEvolutionEvaluator`, `AutomationTypeRegistry`, `AutomationTypeSerializer`, `types.json`, Issue #10), deterministic expression lexer, recursive-descent parser, AST models, canonical/JSON serializer, static type checker, evaluation context contract, and reflection-free evaluator (`ExpressionLexer`, `ExpressionParser`, `ExpressionNode`, `ExpressionSerializer`, `ExpressionTypeChecker`, `IExpressionEvaluationContext`, `ExpressionEvaluationContext`, `ExpressionEvaluator`, `ExpressionDiagnosticCodes`, Issue #11), typed variable declaration models, hierarchical scope store, environment variable providers, value propagation, and variable validation (`AutomationVariableDeclaration`, `AutomationVariableStore`, `IEnvironmentVariableProvider`, `EnvironmentValueConverter`, `AutomationVariableValidator`, `VariableDiagnosticCodes`, Issue #4), manifest/script/graph serialization and converter pipeline (`AutomationManifestSerializer`, `AutomationScriptSerializer`, `AutomationGraphSerializer`), standalone and package-level validation (`AutomationManifestValidator`, `AutomationScriptValidator`, `AutomationGraphValidator`, `AutomationPackageValidator`), dependency specification and version range checking (`PackageVersionRangeHelper`), ZIP archive creation (`AutomationPackageBuilder`), archive inspection (`AutomationPackageReader`), path normalization and traversal defense (`PackagePathHelper`), safe extraction (`AutomationPackageExtractor`), and unified facade (`AutomationPackageService`).
  - Dependencies: References `AutoCore` and `AutoPackages.Abstractions`. Built-in `System.IO.Compression` and `System.Text.Json`.
- **`AutoPackages.Tests`** (`tests/AutoPackages.Tests/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Unit and behavioral tests for service package validation, static assembly inspection without code execution, ordinary NuGet package classification, target framework compatibility, malformed metadata detection, dependency validation, and sample package verification.
- **`AutoPackages.Abstractions.Tests`** (`tests/AutoPackages.Abstractions.Tests/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Contract compliance tests, metadata reflection and validation tests, execution context double tests, public type descriptor tests, packaging tests, and external-consumer independence tests.
- **`AutoSerialization.Tests`** (`tests/AutoSerialization.Tests/`)
  - Target Framework: `net10.0`.
  - Responsibilities: Unit and behavioral tests for packaging, path safety, manifest serialization and deserialization, structural/semantic manifest validation, script serialization and validation, graph models/serialization/validation/independence, variable declarations/scopes/lifetimes/environment integration/propagation (Issue #4), resource limits, deterministic archives, cancellation, safe extraction, and manifest/script/graph security/isolation (no package restoration, no script/action execution, prohibition of secret values).
  - Test Stack: `xunit.v3` with Microsoft.Testing.Platform runner and `NSubstitute` for mocking.
- **`templates/AutoPackages.ServiceStarter`**
  - Official starter project and `dotnet new` template (`autosharp-service`) for authoring service plugins.
- **`samples/SampleTextService`**
  - Separately compiled and packaged sample plugin proving external-consumer independence from internal AutoMAUI projects.

### Planned Components (Subsequent Issues)

- **`AutoRuntime`** — execution engine, variables, execution context, scheduling, cancellation, timeouts, and invocation of registered services.
- **`AutoPackages` (follow-up in Issue #8)** — NuGet feed integration, service package discovery, cache management, download/restore, and runtime assembly loading lifecycle.
- **`AutoReporting`** — report renderers for console, Markdown, JSON, and CI-oriented formats.
- **`AutoSharp`** — CLI host and command parsing; composes the shared projects and exposes validation/execution commands.
- **`AutoMAUI.*`** — IDE-facing projects (.NET MAUI Blazor Hybrid host, package browser, designer, graph renderer, and project/storage manager).

## Dependency Direction

- `AutoCore` is the lowest-level shared contract/model project.
- `AutoPackages.Abstractions` is completely self-contained and independently consumable by external third-party plugins.
- `AutoSerialization` depends on `AutoCore`.
- `AutoPackages` depends on `AutoCore` and consumes `AutoPackages.Abstractions`.
- `AutoRuntime` depends on `AutoCore` and consumes `AutoPackages.Abstractions`.
- `AutoReporting` consumes execution result contracts from `AutoCore`.
- `AutoSharp` composes the runtime, package system, serialization, and reporting.
- `AutoMAUI` projects may consume shared contracts and invoke AutoSharp, but shared runtime projects must never reference AutoMAUI projects.
- UI frameworks (MAUI, MudBlazor, Cytoscape) must never be referenced by `AutoCore`, `AutoPackages.Abstractions`, or `AutoSerialization`.

## Public service SDK and plugin authoring

Issue #17 introduces a separately versioned public NuGet package for service authors (`AutoPackages.Abstractions`) and an official starter project/template. The SDK is the single source of truth for service interfaces, the explicit service marker/metadata, capability descriptors, and service-facing context abstractions. It must remain independent of the UI and private runtime implementation projects.

Planned ownership boundaries:
- **Public SDK / starter:** Issue #17; plugin authors compile against this package and build their own NuGet service packages.
- **Service package format and validation:** Issue #7; consumes the SDK contract and rejects ordinary/incompatible NuGet packages.
- **Feed discovery, restore, cache, load and registration:** Issue #8.
- **Automation dependency declaration:** Issue #2; records runtime plugin dependencies, not a redundant build-time reference to the SDK.
- **Execution and invocation:** Issues #12 and #13; runtime implementations are injected and never exposed as required plugin compile-time dependencies.

Do not add SDK contracts directly to AutoMAUI UI projects or define a second service marker/base class inside AutoPackages.
