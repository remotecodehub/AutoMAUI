# AutoMAUI implementation guidelines

These guidelines define enduring engineering rules for agents and contributors across **all branches and future issues**. They complement, but do not replace, the product specification, issue acceptance criteria, architecture documentation, serialization contracts, and existing code.

## Read first

- [`AGENTS.md`](../AGENTS.md) — mandatory repository-wide workflow and invariants.
- [Architecture and boundaries](architecture-and-boundaries.md) — project ownership, dependency direction, and scope.
- [.NET coding standards](dotnet-coding-standards.md) — .NET 10/C# practices and maintainability.
- [Async and concurrency](async-and-concurrency.md) — asynchronous I/O, cancellation, task lifetime, and races.
- [Nullability and types](nullability-and-types.md) — nullable contracts, validation, and the automation type system.
- [Logging and observability](logging-and-observability.md) — structured events, levels, and operation stages.
- [Error handling and diagnostics](error-handling-and-diagnostics.md) — expected failures, exceptions, and stable diagnostics.
- [Testing strategy](testing-strategy.md) — unit/integration/E2E boundaries, deterministic tests, and coverage.
- [Security and validation](security-and-validation.md) — trust boundaries, archives, paths, expressions, and secrets.
- [Documentation and delivery](documentation-and-delivery.md) — documentation updates, verification, diff review, and reporting.

## Which sources answer which questions?

| Question | Source |
|---|---|
| What belongs in this feature or release? | `automaui.spec.v0.json` and the relevant GitHub issue |
| Where should a type or behavior live? | `docs/ARCHITECTURE.md`, `docs/PROJECT-STRUCTURE.md`, and existing contracts |
| What is the canonical automation/package format? | `docs/AUTOMATION-FORMAT.md` and `docs/schemas/` |
| How do we build and test this repository? | `docs/DEVELOPMENT.md` and the existing scripts/workflows |
| How should code be implemented? | The guidelines in this directory, reconciled with actual project patterns |
| What is the current behavior? | Source code and tests on the target branch |

## Applying these guidelines

1. Read the guideline relevant to the change; read all related guidelines for cross-cutting changes.
2. Prefer a documented, existing contract over an agent's preferred framework or coding style.
3. If a guideline appears to conflict with the actual architecture, specification, or accepted issue, investigate and document the conflict rather than blindly following it.
4. Keep the rules model- and vendor-neutral. Do not add instructions tied to a specific LLM unless a technical limitation is demonstrable and broadly applicable.
5. When project conventions change, update the guideline and the conceptual documentation that owns the affected contract in the same authorized change.