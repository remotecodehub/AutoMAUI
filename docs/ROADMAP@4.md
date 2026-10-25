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
