# AutoMAUI implementation roadmap

This document tracks the planned implementation order, scope, dependencies, and remaining validation work for the GitHub Issues that define the AutoMAUI automation format and execution platform.

- Repository: [remotecodehub/AutoMAUI](https://github.com/remotecodehub/AutoMAUI)
- Tracking source: linked GitHub Issues. Update this roadmap when an issue is implemented, reviewed, or its dependency status changes.
- Status is intentionally split into **implementation**, **blocking pending work**, and **non-blocking follow-up**. An unchecked item does not automatically block closing an issue; use the issue's acceptance criteria and the dependency notes below.
- Format versioning is independent from the AutoMAUI application version, NuGet SDK version, service-contract version, individual service package version, and target framework compatibility.

## Recommended implementation order

The order is dependency-driven, not numeric:

## Recommended implementation order

The order is dependency-driven, not numeric:

1. [Issue #1 — Automation ZIP](https://github.com/remotecodehub/AutoMAUI/issues/1) — **implemented / closed**
2. [Issue #16 — Format versioning and compatibility](https://github.com/remotecodehub/AutoMAUI/issues/16) — **implemented / closed**
3. [Issue #2 — Index JSON](https://github.com/remotecodehub/AutoMAUI/issues/2) — **implemented / closed**
4. [Issue #17 — AutoPackages.Abstractions and plugin authoring](https://github.com/remotecodehub/AutoMAUI/issues/17) — **implemented / closed; prerequisite delivered**
5. [Issue #7 — Service packages](https://github.com/remotecodehub/AutoMAUI/issues/7) — **implemented / closed**
6. [Issue #3 — Automation scripts](https://github.com/remotecodehub/AutoMAUI/issues/3) — **implemented / closed**
7. [Issue #9 — Automation graph](https://github.com/remotecodehub/AutoMAUI/issues/9) — **implemented / closed**
8. [Issue #10 — Type system](https://github.com/remotecodehub/AutoMAUI/issues/10) — **implemented / closed**
9. [Issue #11 — Expressions](https://github.com/remotecodehub/AutoMAUI/issues/11) — **implemented / closed**
10. [Issue #4 — Variables and configuration](https://github.com/remotecodehub/AutoMAUI/issues/4) — **implemented/closed**
11. [Issue #5 — Secrets](https://github.com/remotecodehub/AutoMAUI/issues/5)
12. [Issue #6 — Assets](https://github.com/remotecodehub/AutoMAUI/issues/6)
13. [Issue #12 — Execution context](https://github.com/remotecodehub/AutoMAUI/issues/12)
14. [Issue #8 — Service discovery and registry](https://github.com/remotecodehub/AutoMAUI/issues/8)
15. [Issue #27 — AutoSharp CLI](https://github.com/remotecodehub/AutoMAUI/issues/27)
16. [Issue #28 — AutoMAUI IDE](https://github.com/remotecodehub/AutoMAUI/issues/28)
17. [Issue #13 — Execution runtime](https://github.com/remotecodehub/AutoMAUI/issues/13)
18. [Issue #14 — Execution result](https://github.com/remotecodehub/AutoMAUI/issues/14)
19. [Issue #15 — Reporting](https://github.com/remotecodehub/AutoMAUI/issues/15)

Issue #17 is already complete, so its position represents its architectural prerequisite role rather than new work that must be repeated. Do not reopen or duplicate its public SDK contracts when implementing dependent issues.

Issues #27 and #28 form the pre-runtime tooling milestone. AutoSharp CLI is intentionally implemented before the AutoMAUI IDE so that the IDE consumes CLI-owned authoring, validation, build, packaging, and service operations instead of implementing parallel pipelines. Neither issue requires the execution runtime from #13.

The execution runtime remains intentionally downstream of the tooling milestone: #13 consumes the automation contracts, execution context, resolved service packages, and the authoring/tooling layer established before it. Execution results and reporting remain downstream of #13.


Issue #17 is already complete, so its position represents its architectural prerequisite role rather than new work that must be repeated. Do not reopen or duplicate its public SDK contracts when implementing dependent issues.

## Dependency overview

- **#1 → #16 → #2:** establish the portable ZIP container, define version compatibility, then finalize the complete manifest schema.
- **#17 → #7 → #8 → #13:** public service authoring contracts first, then the runtime-facing package marker/validation contract, package discovery and restore, and finally execution.
- **#2 → #3 / #4 / #5 / #6:** manifest references and declarations need a stable schema before script, variable, secret, and asset declarations can be finalized.
- **#9 → #10 → #11:** graph model precedes its type system and expression representation/evaluation. Coordinate graph and expression semantics with scripts and manifest entrypoints.
- **#4 / #5 / #6 / #17 → #12:** execution context consumes the public SDK boundary and must provide the agreed variable, secret, and asset APIs.
- **#2 / #3 / #7 / #8 / #9 / #10 / #11 / #12 → #13:** the runtime integrates validated manifests, graph/scripts, types/expressions, execution context, and resolved service packages.
- **#13 → #14 → #15:** reporting depends on a stable execution-result contract produced by the runtime.

A dependency is **blocking** when the downstream contract cannot be implemented correctly without it. Documentation, extra end-to-end evidence, or runtime integration intentionally owned by a later issue is **non-blocking** for an earlier issue unless that issue's acceptance criteria explicitly require it.

---

## Issue tracking

### Issue #1 — Automation ZIP

**Status:** Implemented and closed. The portable ZIP package, root layout, deterministic packaging, path safety, resource limits, validation, and safe extraction are established.

- [x] Define ZIP root layout, required/optional files, and workspace-to-archive mapping.
- [x] Implement deterministic path normalization and traversal/collision protections.
- [x] Add archive validation, structured diagnostics, resource limits, and safe extraction.
- [x] Add tests for valid/invalid archives, deterministic output, cancellation, and extraction safety.
- [x] Require root `index.json` and identify `formatVersion` without implementing the full manifest schema.

**Blocking pending work:** None identified for the closed issue.

**Non-blocking follow-up:**
- [ ] Continue regression coverage as manifest/versioning requirements evolve.
- [ ] Keep plugin package restore, discovery, loading, and execution out of ZIP inspection/extraction; those belong to #7, #8, and #13.

### Issue #16 — Format versioning and compatibility

**Status:** Implemented and closed. Current format remains `0.1`; implementation and CI validation were delivered through merged PR #20.

- [x] Define the `major.minor` version syntax and canonical representation.
- [x] Add numeric version parsing/comparison; do not compare version strings lexicographically.
- [x] Add a central compatibility policy and structured classification results/diagnostics.
- [x] Preserve `0.1` as the only currently supported format version.
- [x] Distinguish format version from application, SDK, service-contract, plugin package, and target-framework versions.
- [x] Integrate compatibility validation for ZIP archives and workspace directories.
- [x] Document producer/consumer compatibility, structural validation, and the migration policy.
- [x] Add tests for current, future, older, malformed, and missing versions; archive/workspace validation; and the migration contract.
- [x] Correctly classify a valid unsupported version when the configured supported-version set is non-contiguous (for example, supported `0.1` and `0.3`, declared `0.2`). Add a regression test and document the chosen deterministic classification.
- [x] Define and test behavior for an empty supported-version set and invalid entries in policy configuration: either reject invalid configuration explicitly or document/test a safe deterministic fallback.
- [x] Re-run targeted tests and full Release build/test validation after the fixes; inspect the final diff.

**Blocking pending work:** None identified; PR #20 was merged into `main`.

**Non-blocking follow-up:**
- [ ] No concrete historical migration is required while no real historical format version exists. Do not invent versions or migrations.
- [ ] A future runtime may execute a registered migrator explicitly and validate its output before use; do not silently migrate future versions backward.
- [ ] The full `index.json` schema belongs to #2, not this issue.

**Workflow constraint for follow-up work:** `.github/workflows/build-test.yml` already has test, coverage, report generation, and GitHub Summary steps. Preserve the report-generation steps and the existing Summary structure. Only add/adjust test or coverage production steps if the current workflow demonstrably fails to produce the expected `coverage.cobertura.*.xml` files; avoid duplicating report generation or changing its output layout.

### Issue #2 — Index JSON

**Status:** Implemented and closed. PR #21 was merged into `main`.

- [x] Define and document the complete root `index.json` schema and required fields.
- [x] Define automation identity, entrypoints, graph/script references, and execution settings.
- [x] Define service-package dependency identities, version/range constraints, and relevant source references.
- [x] Define variable, environment, secret, and asset declarations/references.
- [x] Define validation and diagnostics for missing, malformed, conflicting, or unsupported declarations.
- [x] Add serialization, deserialization, and schema-validation tests.
- [x] Validate third-party service dependency declarations without a hardcoded first-party allowlist.
- [x] Ensure manifest validation never restores or executes service packages.

**Blocking pending work:** None identified; acceptance criteria and regression suites were satisfied and the implementation was merged through PR #21.

**Non-blocking follow-up:** Actual service discovery/restore belongs to #8; runtime execution belongs to #13. Do not pull those implementations into manifest parsing.

### Issue #17 — AutoPackages.Abstractions and plugin authoring

**Status:** Implemented and closed. Public SDK package, service-facing contracts, template, sample service, authoring documentation, tests, and CI validation have been delivered.

- [x] Provide the standalone `AutoPackages.Abstractions` NuGet SDK and public service contracts.
- [x] Provide service marker/metadata, capability/type descriptors, execution-context abstractions, and service-contract versioning.
- [x] Add dedicated contract and packaging/independence tests.
- [x] Provide `AutoPackages.ServiceStarter` and the `autosharp-service` template.
- [x] Provide a separately structured `SampleTextService` using the public SDK.
- [x] Document plugin authoring, version domains, build/pack, and user-controlled publishing.
- [x] Add CI coverage for SDK pack, sample package build/pack, template install/discovery/instantiation, generated consumer restore/build/pack, and package dependency isolation.
- [x] Validate the dedicated CI flow recorded in the issue.

**Blocking pending work:** None for #17's own acceptance criteria; its issue is closed.

**Non-blocking follow-up:**
- [ ] Runtime discovery/loading of a third-party service is not proven by the SDK/template validation alone; this is owned by #7 and #8. Do not duplicate the runtime loader in the SDK issue.

### Issue #7 — Service packages

**Status:** Implemented and closed. PR #22 was merged into `main` after successful remote validation.

- [x] Define the explicit service-package marker/metadata contract using #17's public SDK; do not introduce a competing marker/base contract.
- [x] Define package identity/version, target framework/runtime compatibility, service-contract version, and dependency conventions.
- [x] Define how service capabilities and type/member metadata are exposed to the designer/runtime.
- [x] Add validation and diagnostics for missing/invalid markers, incompatible contracts/frameworks, and dependency conflicts.
- [x] Provide a minimal SDK-authored sample package without private AutoMAUI implementation references.
- [x] Add tests for valid services, ordinary NuGet libraries, malformed metadata, and incompatible packages.

**Blocking pending work:** None identified; PR #22 and its GitHub Actions `workflow_dispatch` validation were successful.

**Non-blocking follow-up:** Discovery, feed restore, caching, and loading belong to #8; actual runtime invocation belongs to #13. Do not pull those runtime behaviors into package validation.

### Issue #3 — Automation scripts

**Status:** Implemented and closed. PR #23 was merged into `main`.

- [x] Define the script document format.
- [x] Define script-to-node mapping and script references from `index.json`.
- [x] Define execution ordering and control-flow representation.
- [x] Define script validation rules and diagnostics.
- [x] Add parser and serialization tests.

**Blocking pending work:** None identified; implementation evidence reports 505/505 automated tests passing and PR #23 was merged.

**Non-blocking follow-up:** Canonical graph AST model and graph transformations belong to #9; type system evaluation belongs to #10; expression parsing and runtime evaluation belong to #11; runtime scheduling and execution belong to #13. Do not pull those implementations into script serialization.

### Issue #9 — Automation graph

**Status:** Implemented and closed. PR #24 was merged into `main` after successful GitHub Actions `workflow_dispatch` validation.

- [x] Define the platform-independent graph document structure.
- [x] Define stable node identity and connectivity.
- [x] Define property, variable, method, and control-flow node kinds.
- [x] Define graph validation and diagnostics.
- [x] Define serialization boundaries and add model/validation tests.
- [x] Keep the graph independent from Cytoscape and UI concerns.
- [x] Do not mark Issue #9 complete until implementation and local test evidence exist.

**Blocking pending work:** None identified; PR #24 merged and the recorded remote validation run passed with 625/625 tests.

**Non-blocking follow-up:** Visual designer integration is not a reason to couple the graph model to UI libraries. Runtime scheduling/execution remains owned by #13. Type system evaluation belongs to #10; expressions belong to #11.

### Issue #10 — Type system

**Status:** Implemented and closed. PR #25 was merged into `main`.

- [x] Define primitive/structured value types and stable serialized identifiers.
- [x] Define type metadata for service/runtime values and schema evolution.
- [x] Define inputs/outputs, nullability, collections, assignability, and conversions.
- [x] Define representation and validation for custom types from third-party services using #17's public contracts.
- [x] Add graph/type tests for missing or incompatible plugin types.

**Blocking pending work:** None identified; PR #25 was merged into `main` after passing automated tests and coverage quality gates.

**Validation evidence:**
- Overall coverage at merge: 94.38% lines, 86.25% branches, 97.05% methods (799/799 tests).
- `AutoCore`, `AutoPackages`, `AutoPackages.Abstractions`, and `AutoSerialization` all satisfy at least 85% for lines, branches, and methods.
- `.github/workflows/build-test.yml` defines a programmatic 85% quality gate for line, branch, and method coverage, including per-assembly enforcement, while preserving the existing ReportGenerator/GitHub Summary flow.
- Dedicated tests cover primitives/nullability, collections/structured types, compatibility/conversions, graph integration, serialization, and security/isolation.

**Non-blocking follow-up:** Unknown plugin types produce deterministic diagnostics (`TYP004`–`TYP010`) without loading plugin implementation assemblies or referencing UI types. Expression parsing/evaluation belongs to #11; variable scopes/lifetimes belong to #4; package discovery/loading belongs to #8; runtime execution belongs to #13.

### Issue #11 — Expressions

**Status:** Implemented and locally validated on `feature/expressions`; PR and remote `workflow_dispatch` validation pending.

- [x] Define expression syntax and serialized representation.
- [x] Define variable/property/service-output references, literals, and basic operators.
- [x] Define expression evaluation context.
- [x] Define type checking and error behavior.
- [x] Add parser, evaluator, and invalid-expression tests.

**Blocking pending work:** None identified for local implementation; 1132/1132 automated tests pass and all assemblies exceed the >= 85% line, branch, and method coverage quality gates. Remote `workflow_dispatch` / PR validation remains pending.

**Validation evidence:**
- Automated test suite: 1132/1132 passed (0 failed, 0 skipped).
- Overall coverage: 94.07% lines (8388/8916), 86.66% branches (5212/6014), 97.55% methods (598/613).
- Per-assembly coverage:
  - `AutoCore`: 97.54% lines, 87.50% branches, 94.73% methods.
  - `AutoPackages`: 97.10% lines, 86.07% branches, 90.58% methods.
  - `AutoPackages.Abstractions`: 99.73% lines, 94.00% branches, 100.00% methods.
  - `AutoSerialization`: 93.19% lines, 86.42% branches, 99.04% methods.
- Dedicated test suites cover lexer/parser (`ExpressionLexerAndParserTests`), static type checking (`ExpressionTypeCheckerTests`), evaluation (`ExpressionEvaluatorTests`), canonical text and JSON AST serialization (`ExpressionSerializationTests`), graph control-flow integration (`ExpressionGraphIntegrationTests`), and security/architectural isolation (`ExpressionSecurityAndIsolationTests`).

**Non-blocking follow-up:** Do not embed arbitrary C# execution, Roslyn scripting, dynamic code generation, or CLR reflection in automation definitions. Variable scopes, lifetimes, persistence stores, and environment-variable binding belong to #4; secret resolution belongs to #5; full runtime execution context belongs to #12; package discovery/loading belongs to #8; runtime graph scheduling and execution belong to #13.

### Issue #4 — Variables and configuration

**Status:** Implemented / closed.

- [x] Define variable scopes, lifetimes, declaration, and initialization.
- [x] Define environment-variable integration.
- [x] Define assignment and output/value propagation semantics.
- [x] Define validation and type-checking rules.
- [x] Add serialization and runtime tests.

**Implementation Summary & Evidence:**
- **Scopes and Lifetimes:** Formalized four deterministic scopes (`Environment`, `Package`, `Workflow`, `Local`) and lifetimes (`Run`, `Workflow`, `Block`) with inner-to-outer resolution order, read-only package variable shadowing protection (`VAR014`), and exited scope invalidation (`VAR011`).
- **Declaration & Initialization:** Extended `AutomationVariableDeclaration` and `AutomationEnvironmentVariableDeclaration` with canonical type descriptor resolution (Issue #10), default values, nullability enforcement (`VAR005`), `readOnly`, `environmentVariable`, and `initialExpression` (with circular dependency detection `VAR015` and Issue #11 evaluation).
- **Environment Integration:** Implemented isolatable `IEnvironmentVariableProvider` (`SystemEnvironmentVariableProvider`, `DictionaryEnvironmentVariableProvider`, `NullEnvironmentVariableProvider`) and `EnvironmentValueConverter` with diagnostic redaction to ensure external values are never stored in packages or leaked in error messages (`VAR008`, `VAR009`).
- **Assignment & Propagation:** Created `AutomationVariableStore` implementing both `IServiceVariables` and `IExpressionEvaluationContext`, with type-checked assignment (`TryAssign`), expression evaluation propagation (`PropagateExpressionToVariable`), node output propagation (`PropagateNodeOutput`, `PropagateScriptNodeOutputs`), graph variable node execution (`variableRead`, `variableWrite`), and loop iteration scoping (`BeginLoopIterationScope`).
- **Validation & Serialization:** Implemented `AutomationVariableValidator` emitting structured `VAR001`–`VAR016` diagnostics, updated JSON schemas (`index.schema.v0.1.json`, `index.json`, `script.json`, `graph.json`), and updated `AutomationManifestConverters`.
- **Validation & Quality Gate Evidence:**
  - Automated tests: 20 dedicated test methods covering declaration, scopes, precedence, environment binding, propagation, and serialization with 100% pass rate.
  - Overall solution: 1,174 tests passing (0 failed, 0 skipped).
  - All assemblies satisfy the >= 85% Line, Branch, and Method coverage quality gates across `AutoCore`, `AutoSerialization`, `AutoPackages`, and `AutoPackages.Abstractions`.

**Blocking dependencies:** #2's declaration schema, #10's type system, and #11's expression/reference semantics.

**Non-blocking follow-up:** Execution-context implementation is completed under #12; define the contract here without duplicating the runtime.

### Issue #5 — Secrets

**Status:** Implemented and locally validated on `feature/secrets`; PR pending.

- [x] Define secret references/declarations without persisting secret values in packages or source control.
- [x] Define the runtime secret-resolution contract.
- [x] Define local secret-provider integration.
- [x] Define CI/provider-independent injection.
- [x] Define masking and logging rules.
- [x] Add security-focused tests.

**Implementation Summary & Evidence:**
- **Provider-Independent Secret Model:** Implemented `SecretReference` and `AutomationSecretDeclaration` with URI/path parsing (`vault://path#key`, `vault/path#key`, `erp/key`), rejecting embedded secret values (`PKG082`), invalid names (`PKG080`), and duplicates (`PKG081`).
- **Runtime Secret-Resolution Contract:** Defined `ISecretProvider`, `SecretResolutionRequest`, `SecretResolutionResult`, and `ISecretProviderRegistry` (`SecretProviderRegistry`) for provider registration and default provider fallback.
- **Service Secret Store:** Implemented `AutomationSecretStore` satisfying `IServiceSecrets` with thread-safe in-memory caching, provider dispatch, required/missing checks, diagnostic tracking (`SEC001`–`SEC008`), and masking registration.
- **Masking & Observability:** Implemented `ISecretMasker`, `SecretMasker`, and `MaskingServiceLogger` redacting all registered secret values and provider tokens (length >= 3) across logs, diagnostics, and reports with `***`.
- **HashiCorp Vault Adapter:** Implemented `HashicorpVaultSecretProvider` and `HashicorpVaultConfiguration` for `hashicorp/vault:latest` (Vault 2.2 HTTP API) supporting KV v2/v1 engines, path normalization, key inference, token authentication, and status code mapping.
- **Docker Integration Tests:** Integrated real container testing against `hashicorp/vault:latest` via `Testcontainers` (4.16.0) with dynamic port binding, synthetic secret verification, 404/403 handling, network failure, and execution context masking without leaks.
- **Validation & Quality Gate Evidence:**
  - Automated tests: 1,269 / 1,269 passing (0 failed, 0 skipped).
  - 58 new tests across 6 dedicated test suites covering models, isolation, mocking, masking, real Docker Vault integration, and edge branches.
  - Overall solution coverage: 91.22% lines, 85.89% branches, 97.04% methods.
  - Per-assembly coverage:
    - `AutoCore`: 97.54% lines, 87.50% branches, 94.73% methods [PASS]
    - `AutoPackages`: 97.10% lines, 86.07% branches, 90.58% methods [PASS]
    - `AutoPackages.Abstractions`: 99.73% lines, 94.00% branches, 100.00% methods [PASS]
    - `AutoSerialization`: 90.10% lines, 85.59% branches, 97.94% methods [PASS]
  - All assemblies exceed the >= 85% line, branch, and method quality gates.

**Blocking dependencies:** #2's manifest declarations and #12's execution-context contract.

**Non-blocking follow-up:** Concrete CI-provider adapters may be added later; never store credentials in ZIPs or logs.

### Issue #6 — Assets

**Status:** Open.

- [ ] Define asset declarations and safe package-relative paths.
- [ ] Define supported asset types and path semantics.
- [ ] Define package inclusion rules.
- [ ] Define runtime asset resolution.
- [ ] Validate missing/invalid assets.
- [ ] Add packaging and runtime tests.

**Blocking dependencies:** #1's package/path safety and #2's manifest declarations; #12 provides runtime access.

**Non-blocking follow-up:** Do not weaken ZIP path safety or introduce arbitrary filesystem access.

### Issue #12 — Execution context

**Status:** Open.

- [ ] Define stable public service-facing context interfaces using #17's SDK boundary.
- [ ] Define workspace and safe package-relative path semantics.
- [ ] Define access to variables, environment, secrets, and assets.
- [ ] Define cancellation and timeout propagation.
- [ ] Define logging, diagnostics, and execution metadata.
- [ ] Define contract versioning and optional-capability behavior.
- [ ] Add isolation/runtime tests, including a separately compiled plugin consuming #17.

**Blocking dependencies:** #17's public SDK is available; final behavior depends on #4, #5, and #6.

**Non-blocking follow-up:** Concrete context implementations belong in runtime infrastructure, not in the public abstractions package.

### Issue #8 — Service discovery and registry

**Status:** Open.

- [ ] Define configured NuGet feeds and secure credential integration using supported NuGet mechanisms.
- [ ] Discover only explicitly marked service packages according to #7 and #17.
- [ ] Restore declared service dependencies and compatible transitive dependencies into a controlled cache.
- [ ] Support third-party feeds/packages without a first-party allowlist.
- [ ] Validate identity, version, framework, contract version, and source before loading.
- [ ] Register capabilities through #17's public contracts.
- [ ] Define cache ownership, updates/removal, conflicts, and recovery.
- [ ] Define and test load/unload isolation limits; do not claim safe unloading without evidence.
- [ ] Add offline unit tests for feed/discovery/restore/cache/lifecycle behavior.

**Blocking dependencies:** #7's package contract, #17's public SDK, and #2's dependency declarations.

**Non-blocking follow-up:** Real external feeds are not required for unit tests; credentials must never be persisted in packages or logs.

### Issue #13 — Execution runtime

**Status:** Open.

- [ ] Define the validated package-to-execution lifecycle and execution plan.
- [ ] Integrate declared service dependency restore/resolution from #8.
- [ ] Validate package identity/version/framework/contract compatibility before loading.
- [ ] Register and invoke services through #17's stable contracts.
- [ ] Integrate graph validation and deterministic node execution.
- [ ] Define failure, cancellation, timeout, cleanup, and diagnostics behavior.
- [ ] Add end-to-end tests using a separately built plugin referencing only #17.

**Blocking dependencies:** #2, #3, #7, #8, #9, #10, #11, and #12.

**Non-blocking follow-up:** Inspection and validation must never execute plugin code. Do not claim an untrusted-code sandbox without a separate design and evidence.

### Issue #14 — Execution result

**Status:** Open.

- [ ] Define the execution-result schema and overall status.
- [ ] Define step-level states, outputs, errors, and diagnostics.
- [ ] Define timing and execution metadata.
- [ ] Define artifact references.
- [ ] Define serialization and backward-compatibility rules.
- [ ] Add result-model and serialization tests.

**Blocking dependencies:** #13's execution lifecycle and failure/result semantics.

**Non-blocking follow-up:** Keep the result contract independent of a specific report renderer or CI provider.

### Issue #15 — Reporting

**Status:** Open.

- [ ] Define a reporting-renderer contract.
- [ ] Implement console output.
- [ ] Implement Markdown output.
- [ ] Implement machine-readable JSON output.
- [ ] Define CI annotation integration boundaries.
- [ ] Ensure secret values are masked in reports.
- [ ] Add renderer tests.

**Blocking dependencies:** #14's stable result schema.

**Non-blocking follow-up:** Provider-specific presentation adapters should consume the same structured result rather than change execution semantics.

---

## Global completion and maintenance rules

- [ ] For every issue, link implementation and validation evidence in that GitHub Issue before closure.
- [ ] Preserve separation between public SDK contracts, runtime implementations, package format, service contract version, and NuGet package versions.
- [ ] Add tests with each behavior change. Prefer deterministic, offline unit tests; keep network-dependent integration tests separate.
- [ ] Reuse the existing GitHub Actions test/coverage/report pipeline. Do not duplicate coverage generation or rewrite the existing GitHub Summary layout just to add tests.
- [ ] Update this roadmap when issue order, dependencies, or blocking/non-blocking status changes.
- [ ] Do not mark a task complete based solely on documentation if its acceptance criteria require implementation or test evidence.
