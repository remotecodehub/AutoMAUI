# Architecture and dependency boundaries

## Goals

Keep AutoMAUI portable, maintainable, testable, and independent of specific visual frameworks, CI providers, and concrete plugins. The canonical automation model and public contracts must remain usable without the editor UI.

## Ownership

Use the current project structure and `docs/PROJECT-STRUCTURE.md` as the exact authority. At a conceptual level:

- **AutoMAUI:** authoring experience, UI, and orchestration of authoring workflows.
- **AutoSharp:** CLI/runtime responsibilities.
- **AutoCore:** shared domain concepts and provider-neutral contracts.
- **AutoSerialization:** automation format, manifests, graph representation, type representation, and serialization.
- **AutoPackages:** runtime-facing package/service concerns assigned to this project by the current architecture.
- **AutoPackages.Abstractions:** public SDK contracts for service/plugin authors.
- **AutoRuntime and AutoReporting:** future areas; do not assume they exist or implement their planned responsibilities early without authorization.

These descriptions do not supersede the actual project tree or the architecture document.

## Dependency rules

- Keep project references acyclic. Dependencies must point toward the layer that owns a contract; avoid circular references and dependency inversion violations.
- Do not add UI, MAUI, Cytoscape, CI-provider SDKs, or concrete plugin references to provider-neutral domain/contract/serialization layers.
- Put interfaces at the boundary that owns the abstraction. Avoid duplicate interfaces, DTOs, registries, validators, diagnostics, or type systems.
- Avoid referencing internal implementation projects from the public plugin SDK. Public SDK contracts should remain declarative and stable.
- Add a dependency only when it materially solves the scoped requirement. Prefer existing platform/framework capabilities and established repository packages over unnecessary libraries.
- Do not add reflection, dynamic loading, or assembly inspection as a shortcut around declarative contracts.

## Canonical automation model

- Treat the canonical automation representation as a domain/serialization contract independent of the visual editor.
- A visual graph/editor library is presentation and interaction infrastructure, not the source of truth for automation semantics.
- Preserve stable identifiers and the existing graph, edge, node, type, and serialization contracts.
- Keep expression semantics, script semantics, variable/configuration semantics, and execution semantics distinct according to their owning issue and documented contracts.
- Never redefine script functionality inside expressions or duplicate the existing automation type model.
- Keep automation type identity separate from CLR type, assembly, and NuGet package identities. Do not serialize assembly-qualified CLR names as canonical automation type identities.

## Scope discipline

- Read the current issue and acceptance criteria before coding. Check dependencies and prior issues to determine which contracts already exist.
- Implement only the current issue and the minimal prerequisites necessary to satisfy it.
- Do not implement future roadmap features preemptively, even if a larger abstraction seems convenient.
- If an issue requires a genuine architecture change, identify affected projects and contracts, explain the trade-off, and update the relevant docs/specification/acceptance criteria when authorized.
- Avoid broad refactors bundled into a feature change. Isolate necessary refactors and preserve behavior with tests.

## Review checklist

- Does each new type belong in the project that owns its responsibility?
- Are project references still acyclic?
- Is any UI, provider, plugin implementation, or infrastructure leaking into a provider-neutral layer?
- Does the change duplicate an existing abstraction or undermine a serialized/public contract?
- Is the change within the accepted scope?
- Are architecture and format docs updated when behavior or ownership changes?