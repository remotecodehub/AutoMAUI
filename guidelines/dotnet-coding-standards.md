# .NET 10 and C# coding standards

## Baseline

- Target the repository's configured .NET 10 SDK and project target frameworks. Preserve `AutoMAUI.slnx`; do not introduce a competing solution or upgrade frameworks without approval.
- Preserve nullable reference types and existing build configuration. Do not weaken compiler/analyzer settings merely to make a build pass.
- Follow established naming, namespace, folder, formatting, and API patterns in the target project. Consistency with the codebase takes precedence over personal stylistic preference.
- Prefer clear, maintainable code over clever or overly compressed code. Keep methods focused and responsibilities explicit.
- Use modern C# features when they improve clarity and fit the repository's language version. Do not use new syntax merely for novelty.

## Design and implementation

- Keep domain logic separate from I/O and infrastructure. Inject external dependencies at clear boundaries and make behavior testable.
- Prefer immutable values for contracts and state that should not change. Do not introduce mutable global state or service locators as shortcuts.
- Avoid unnecessary abstractions, speculative generalization, deep inheritance, and premature optimization.
- Make invalid states difficult to represent where practical, but validate data received from external boundaries at runtime.
- Use explicit, meaningful names for public concepts, methods, parameters, diagnostics, and test cases.
- Avoid unexplained magic strings/numbers. Use existing constants, identifiers, enums, or typed descriptors when they represent stable concepts.
- Do not swallow exceptions, ignore failed results, or use empty catch blocks.
- Avoid broad catch clauses unless the layer can meaningfully recover or translate the failure. Preserve the original exception and relevant context when translating.
- Dispose owned disposable resources deterministically. Use `using`/`await using` according to the resource contract; do not dispose resources owned by callers.
- Do not block synchronously on asynchronous work. See [async and concurrency](async-and-concurrency.md).

## Public contracts and documentation

- Treat public APIs, plugin SDK contracts, manifests, serialized fields, diagnostics, and schema identifiers as compatibility-sensitive.
- Add or update XML documentation for public APIs and contracts in line with existing project conventions. Explain intent and constraints, not the obvious syntax.
- Document non-obvious invariants and reasons in code comments. Do not use comments as a substitute for understandable code or comprehensive tests.
- When changing a public or serialized contract, consider compatibility, validation, migration/evolution, and affected samples/tests/docs before implementation.
- Prefer existing diagnostic/error conventions over ad-hoc strings or generic exceptions.

## Dependencies

- Inspect existing dependencies before adding a package. Prefer the framework and libraries already used by the repository.
- Add a new package only when it is justified, compatible with supported platforms, maintained, and necessary for the accepted scope.
- Do not introduce a dependency solely to avoid a small, clear implementation. Do not add UI or provider-specific dependencies to portable domain/contract layers.
- Never add a package version that silently changes the repository's supported framework or public API assumptions.

## Code review checklist

- Is the code readable and focused?
- Are dependencies and ownership clear?
- Are public APIs and serialization compatibility preserved?
- Are nullability, disposal, cancellation, diagnostics, and logging correct?
- Are comments documenting rationale rather than narrating every statement?
- Are tests meaningful and deterministic?
- Are generated files, unrelated formatting, and accidental package changes excluded?