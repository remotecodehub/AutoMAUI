# AutoMAUI Architecture

## Purpose

AutoMAUI is a visual authoring environment for portable automations. AutoSharp is the independent .NET CLI/runtime that executes an automation package. The platform must remain cloud- and CI-provider-agnostic: GitHub Actions, Azure DevOps, GitLab CI, Jenkins, local machines, and future runners are adapters around AutoSharp rather than execution engines embedded in the product.


## Canonical storage architecture (Issue #6 — Storage)

**This section supersedes any earlier workspace/Git-backed storage assumptions in this document.** AutoMAUI does not use Git to version automations in the current milestone. Versioning, history, snapshots, branches and rollback are deferred until after the first complete run of the storage + secrets architecture.

The application data root is `$HOME/.automaui/` (or the platform-equivalent home directory):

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

These are organizational roots and explicit container-volume mount points, not file-based automation workspaces. Project directories must not contain Git metadata, checked-out definitions, assets, extracted packages, generated ZIPs, local JSON database exports, or secrets. `.VOL` contains only service-managed container persistence data.

### Persistence boundaries

- **Automation definitions and asset metadata/bytes:** MongoDB via the MongoDB .NET SDK/driver; binary assets use GridFS. Application code accesses these through storage contracts. For local Docker MongoDB, use a Docker-managed named volume or configured cloud MongoDB; do not add a host-mounted database directory under `PROJECTS/` or alter the declared host directory tree.
- **Configuration, users and environments:** relational database persistence behind application-owned contracts. Do not persist domain records as local JSON/YAML/XML files.
- **Secrets:** existing Issue #5 provider-neutral abstraction (`ISecretProvider` and its registry). Local deployments may use Dockerized HashiCorp Vault with persistent data under `CONFIGURATION/SECRETS/.VOL`; automation deployments may use local Docker-hosted Vault or cloud Vault by configuration. Secret values are never written to automation data, manifests, ZIPs, logs or diagnostics.
- **ZIP artifacts:** retain the portable ZIP with root `index.json`, but build it on demand by reading provider-backed definitions and streaming referenced assets. A ZIP is an export/execution artifact, not canonical persistence.
- **Development/runtime configuration:** DEV uses local Docker services. AUTOMATION may select local Docker services or cloud services through configuration. MongoDB access uses the MongoDB SDK/driver; secret access uses the existing secrets provider abstraction. Provider endpoints and credentials never belong in an automation definition.

No storage implementation may require a persistent project workspace or use Git. Temporary files, if unavoidable, must be bounded, short-lived, securely created, and cleaned up on success, failure and cancellation. Prefer streams over materializing payloads on disk.

## Architectural principles

- **Portable artifact:** an automation is distributed as a ZIP whose root contains `index.json` and all required automation-owned files.
- **Runtime separation:** AutoMAUI authors and manages automations; AutoSharp loads and executes them.
- **Extensible capabilities:** automation actions are supplied by NuGet service packages, not hardcoded into AutoSharp or the IDE.
- **Canonical model:** a platform-independent automation graph/AST is the source of truth. Cytoscape is only the visual editor and renderer.
- **Provider neutrality:** secrets, environment configuration, package feeds, logging, and CI integration are exposed through contracts with provider-specific adapters.
- **Structured results:** execution produces a stable result model; console, Markdown, JSON, and CI reports are renderers of that model.
- **Versioned contracts:** package format, graph schema, service-package metadata, and runtime contracts must be versioned and validated.
- **Security by explicit trust:** service packages execute code. Package sources and installed packages must be visible to the user; secrets must never be serialized as values into automation artifacts.

## Main components

### AutoMAUI

The .NET MAUI Blazor Hybrid application is the IDE and repository manager. It provides:
- automation creation and editing;
- a MudBlazor UI and Cytoscape-based graph designer;
- service package feed configuration and package discovery;
- repository and automation ZIP lifecycle;
- local execution orchestration through AutoSharp;
- display of execution status, logs, and reports.

The UI must not become the canonical automation format or duplicate the runtime's execution logic.

### AutoSharp

AutoSharp is a .NET CLI entry point for validating and executing automation ZIP files. It should be usable locally and from CI/container environments without starting the MAUI application. Its responsibilities include:
- validate the archive and `index.json`;
- resolve declared service-package dependencies from configured NuGet feeds;
- load service packages and register their capabilities;
- deserialize and validate the automation graph;
- construct an execution plan and execute it;
- produce a structured execution result and requested reports;
- return meaningful process exit codes for success, failure, invalid input, and runtime errors.

### AutoCore

AutoCore contains shared, platform-independent domain contracts: graph/node/edge models, type definitions, expression contracts, service metadata contracts, execution contracts, and validation abstractions. It must not depend on MAUI, MudBlazor, Cytoscape, a CI provider, or a specific secrets provider.

### AutoRuntime

AutoRuntime executes a validated automation. It owns the execution context, variable scope, expression evaluation integration, node scheduling, service invocation, cancellation, timeouts, and runtime events. It consumes service abstractions and should not depend on UI projects.

### AutoPackages

AutoPackages discovers, restores, validates, loads, registers, unloads, and removes AutoSharp service packages. Service packages are NuGet packages explicitly marked as AutoSharp service packages through a documented marker/metadata contract and a shared marker library. Ordinary NuGet packages must not appear as service packages in the IDE browser.

Package load/unload must have explicit lifecycle rules. Assembly isolation and unloadability should be considered; do not claim safe unloading unless dependency and static-reference behavior is tested. Treat packages as executable code and make trust/source information visible.

### AutoSerialization

AutoSerialization owns the ZIP layout, `index.json` manifest validation, format versioning and compatibility enforcement, graph serialization, the platform-independent automation type system (Issue #10), and the deterministic expression model, parser, type checker, and evaluator (Issue #11). Format versioning is strictly independent of runtime, application, and plugin NuGet versions; format compatibility is verified deterministically prior to execution. Serialization, type checking, and expression evaluation must not depend on Cytoscape UI state, execute arbitrary C#, or load plugin assemblies.

### Type System (Issue #10)

The AutoMAUI type system defines a platform-independent, serializable, and deterministic model for representing and validating values across service properties, method parameters, method outputs, declared variables, graph nodes/edges, and expressions (Issue #11).

Key architectural invariants of the type system:
- **Separation of Identities:** `type identity != CLR type identity != assembly identity != package identity`. Assembly-qualified CLR names (such as `MyPlugin.Dto, MyPlugin, Version=1.0.0.0, Culture=neutral, PublicKeyToken=...`) are strictly forbidden as canonical type identities.
- **Primitive and Built-in Types:** `string`, `int`, `long`, `double`, `bool`, `datetime`, `bytes`, `object`, `void`, and the `null` literal type.
- **Explicit Nullability:** Distinguishes non-nullable types (`T`), nullable types (`T?`), and the `null` literal type (`null`) across both value-semantic (`int`, `long`, `double`, `bool`, `datetime`) and reference-semantic (`string`, `bytes`, `object`, collections, structured types) categories without executing runtime values.
- **Collections:** Homogeneous collections (`T[]` / `collection<T>`) with independent collection nullability (`T[]?`) and element nullability (`T?[]`), supporting reference-element covariance to `object[]` while preserving value-element invariance.
- **Structured Custom Types:** Service-qualified custom types (`service/<service-id>/<type-id>[@<schema-version>]`) described declaratively via `StructuredTypeDescriptor` and `StructuredTypePropertyDescriptor`, with deterministic schema evolution evaluation (`TypeSchemaEvolutionEvaluator`).
- **Public SDK Integration:** Maps seamlessly to and from `PublicTypeDescriptor` and `ServiceDescriptor` in `AutoPackages.Abstractions` via `AutomationTypeDescriptor` and `AutomationTypeRegistry`, without duplicating the public SDK or executing/loading third-party assemblies.

### Expressions (Issue #11)

The AutoMAUI expression subsystem (`AutoSerialization/Expressions`) defines the deterministic, serializable DSL used by automation graphs to resolve values, reference declared variables and node/service outputs, access structured properties, and evaluate conditional logic without embedding arbitrary C# execution:
- **Separated Pipeline:** `ExpressionLexer` (tokenization) -> `ExpressionParser` (recursive-descent AST construction) -> `ExpressionNode` AST -> `ExpressionSerializer` (canonical text & JSON AST persistence) -> `ExpressionTypeChecker` (static type inference and validation over `AutomationTypeRegistry` and `AutomationGraphDocument`) -> `ExpressionEvaluator` + `IExpressionEvaluationContext` (deterministic, reflection-free evaluation).
- **Security & Isolation:** Prohibits method calls, C# keywords (`new`, `typeof`, `nameof`), Roslyn scripting, dynamic code compilation, CLR reflection (`PropertyInfo.GetValue`), and CLR assembly-qualified type names.
- **Graph Integration:** `AutomationGraphValidator` validates `controlFlow.condition` and `controlFlow.collection` expressions statically for both syntax and type compatibility without executing graph nodes.

### Variables and Configuration (Issue #4)

The AutoMAUI variable subsystem (`AutoSerialization/Variables`) defines the hierarchical, type-checked, and deterministic variable store and configuration system across manifests, scripts, and graphs:
- **Hierarchical Scopes and Lifetimes:** Enforces four explicit scopes (`Environment`, `Package`, `Workflow`, `Local`) with deterministic lifetimes. Variable resolution searches from innermost local frames to outermost environment. Shadowing a read-only package variable is forbidden (`VAR014`), and references to exited scope variables fail with explicit diagnostics (`VAR011`).
- **Store & Expression Integration:** `AutomationVariableStore` implements both `IServiceVariables` (runtime service context contract) and `IExpressionEvaluationContext` (DSL evaluation contract), ensuring unified value propagation across service executions and canonical expressions.
- **Environment Isolation:** Access to external host configuration is mediated through the testable `IEnvironmentVariableProvider` and converted via `EnvironmentValueConverter`. Resolved values are never persisted inside automation packages, and sensitive values are never logged in plaintext diagnostics or error messages.
- **Propagation Semantics:** Supports typed assignments, initial expressions (with circular dependency detection `VAR015`), node output propagation (`ScriptOutputDeclaration.AssignToVariable`, `@<nodeId>.<port>`), and graph variable read/write nodes.
- **Type Checking & Validation:** `AutomationVariableValidator` verifies identifier syntax, scope validity, type descriptor compatibility (Issue #10), default value compatibility, and read-only mutability rules (`VAR001`–`VAR016`).

### Secrets and Provider Abstraction (Issue #5)

The AutoMAUI secret subsystem (`AutoSerialization/Secrets`) defines a provider-independent, secure, and masked secret declaration and runtime resolution model:
- **Canonical Model Independence:** Automation manifests (`index.json`), scripts, and graphs declare secret requirements via `AutomationSecretDeclaration` (`name`, `reference`, `required`, `description`). Declarations and references are provider-agnostic (`SecretReference`), supporting scheme URI (`vault://path#key`), path format (`vault/path#key`), and plain path references. The canonical model **never** contains secret values, passwords, tokens, or credentials (`PKG082: SecretValueNotAllowed`).
- **Provider Abstraction:** The platform contract `ISecretProvider` defines runtime resolution (`ResolveAsync(SecretResolutionRequest, CancellationToken)` returning `SecretResolutionResult`). Providers are registered in `ISecretProviderRegistry` (`SecretProviderRegistry`), allowing multiple providers and future backends (e.g. Azure Key Vault, AWS Secrets Manager) without modifying canonical automation definitions.
- **Service Secret Store:** `AutomationSecretStore` implements `IServiceSecrets` from the public SDK (`AutoPackages.Abstractions`), providing service execution contexts with on-demand resolution, in-memory per-execution caching, missing/required secret validation, structured diagnostics (`SEC001`–`SEC008`), and automatic registration with the masking service.
- **HashiCorp Vault Adapter:** `HashicorpVaultSecretProvider` implements `ISecretProvider` using the official, maintained cross-platform `VaultSharp` SDK (v1.17.5.1, Apache-2.0). All SDK-specific types, token authentication (`TokenAuthMethodInfo`), connection settings (`VaultClientSettings`), KV v1/v2 engines, and SDK exceptions (`VaultApiException`) remain strictly encapsulated inside the concrete adapter without leaking into public or domain contracts. Sensitive provider configuration (`VAULT_ADDR`, tokens, and related settings) is injected from deployment configuration at runtime and is never serialized into automation data or packages. Local Docker Vault persists under `CONFIGURATION/SECRETS/.VOL` while cloud Vault is supported via URI configuration.
- **Masking & Security Invariants:** `ISecretMasker` and `SecretMasker` ensure that any resolved secret value or provider authentication token (>= 3 characters) is automatically registered for masking. `MaskingServiceLogger` redacts secrets before emitting logs. Secret values and provider credentials are never written to disk, included in exception messages, printed to console, or leaked into TRX, summaries, or CI reports.

### AutoReporting

AutoReporting converts the structured execution result into output formats such as console text, Markdown, JSON, and CI-oriented formats. Report generation must not own execution decisions.

## Service package model

A service package provides categories of automation capabilities. Public service methods and properties are described by metadata so the IDE can display them as graph elements and the runtime can invoke them consistently.

- Methods with no return value are action nodes.
- Methods with a return value expose an output port.
- Method parameters are inputs that may be literals, expressions, variables, or values produced by connected nodes.
- Properties and variables participate in the same type-checked value flow where appropriate.
- The graph stores stable service/type/member identifiers, not UI component identifiers.
- Service package identity, version, source feed, and compatibility metadata are declared in the automation manifest.

The shared service contract library is referenced by service packages and the runtime. Adding a package must not require recompiling AutoSharp for every new service. Runtime discovery and registration must be based on the explicit contract, not arbitrary reflection over every installed assembly.

## Execution lifecycle

1. Open and validate the automation ZIP.
2. Read `index.json` and check format/runtime compatibility.
3. Resolve configuration, assets, and secret declarations without embedding secret values in the ZIP.
4. Restore and validate the declared service packages from configured feeds.
5. Load/register service capabilities.
6. Deserialize and validate the canonical graph, including node/member references and type-compatible connections.
7. Build an execution plan and run nodes according to graph dependencies and defined control-flow rules.
8. Capture logs, outputs, errors, timing, cancellation, and artifacts in a structured execution result.
9. Render reports and return a process exit code.

Failure at any stage must produce actionable diagnostics and must not be reported as a successful run.

## Application data root and storage

The canonical layout and persistence rules are defined in **Canonical storage architecture (Issue #6 — Storage)** above. This replaces the former `repositories/`, `packages/`, `cache/`, `settings/automaui.db3`, and per-repository `logs/` application-data layout. Do not introduce Git working copies or local file-based automation storage.

## CI and cloud adapters

A CI adapter should:
1. obtain the automation artifact or checkout;
2. provide environment variables, secrets, feed credentials, and required assets through the host's secure mechanisms;
3. invoke AutoSharp with explicit inputs;
4. preserve the process exit code;
5. upload structured results and reports as CI artifacts.

The core runtime must not contain GitHub Actions-specific behavior. GitHub Actions is one adapter among several.

## Security boundaries

- Secret declarations may be serialized; secret values must be resolved at runtime and excluded from ZIPs, source control, logs, and reports by default.
- Service packages are executable code. Feed identity, package identity/version, and trust status should be visible and validated.
- Avoid executing scripts or package code during archive inspection or validation.
- Validate archive paths to prevent traversal and enforce reasonable size limits. Storage-backed package generation should not require extraction to a persistent workspace; any temporary files must be bounded and cleaned up.
- Make cancellation, timeouts, and failures observable.
- Document which operations execute untrusted code and which credentials are exposed to a run.


## Public service SDK and third-party plugins

Service extensibility has two distinct layers that must not be conflated:

1. **Public authoring SDK (Issue #17):** a separately versioned NuGet package (`AutoPackages.Abstractions`) containing the stable public service contracts, explicit service marker/metadata (`[AutoSharpService]`, `IAutoSharpService`), capability and platform-independent type descriptors (`PublicTypeDescriptor`), and service-facing execution-context abstractions (`IServiceExecutionContext`). It must not depend on MAUI, MudBlazor, Cytoscape, or private runtime implementations. The issue also supplies an official starter project/template (`templates/AutoPackages.ServiceStarter`) and a separately built sample service (`samples/SampleTextService`) producing a service `.nupkg`. See `docs/PLUGIN-AUTHORING.md` for complete plugin authoring details.
2. **Runtime package pipeline (Issues #7 and #8):** the service package contract defines what qualifies as a plugin; AutoPackages discovers, restores, validates, caches, and loads compatible service packages from configured feeds.

First-party and user-authored plugins must use the same public SDK and marker. A user must be able to build and publish a plugin to a feed they control without changing AutoSharp or referencing private application projects. The automation ZIP only declares service dependencies; it does not embed the SDK or service-package binaries by default. The manifest distinguishes build-time SDK references from runtime service dependencies.

Treat NuGet plugins as executable code, not as sandboxed merely because they are packages. Show package identity, version, source, and compatibility information, and validate metadata before loading code.
