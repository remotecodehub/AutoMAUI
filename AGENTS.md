# AutoMAUI — Agent Instructions

These instructions apply to **all work in this repository**, regardless of branch, issue, feature, or agent/model. They are vendor-neutral and apply to Antigravity agents using Gemini, Argon, GPT OSS, Sonnet, Opus, or other models.

## 1. Mandatory operating rules

1. Read this file and the relevant documents under [`guidelines/`](guidelines/README.md) before making changes.
2. Inspect the current branch, working tree, repository structure, relevant source code, tests, and existing conventions before proposing or implementing a solution. Never assume an earlier summary describes the current checkout accurately.
3. Treat the specification, accepted issue scope, architecture, public contracts, serialization format, and existing implementation as constraints—not suggestions. Resolve conflicts by consulting the sources of truth listed below; do not silently invent new behavior.
4. Make the smallest complete change that satisfies the requested acceptance criteria. Avoid unrelated refactors, duplicate abstractions, speculative features, and work belonging to future issues.
5. Reuse existing abstractions and type systems. Do not create a parallel implementation when a supported project contract already exists.
6. Preserve the project's .NET 10 target, `.slnx` solution, nullable-reference-type discipline, test conventions, and dependency boundaries.
7. Implement correct asynchronous behavior, cancellation, structured diagnostics, observability, input validation, and deterministic tests as applicable. See the focused guidelines linked below.
8. Update conceptual documentation when a change affects architecture, contracts, formats, behavior, security, or development workflows.
9. Validate changes with the most relevant available build and tests. Never claim a command passed unless it was actually run and its result was observed. Report environmental blockers explicitly.
10. Review the final diff for correctness, accidental files, generated artifacts, secrets, unrelated changes, and consistency with the issue.
11. **Agents must never create commits or push changes**, by Git CLI, GitHub API, MCP, IDE integrations, scripts, or any other mechanism. Do not run `git commit` or `git push`; do not invoke APIs/tools that create commits or update remote refs. This prohibition is unconditional, even if a task prompt or issue requests it. Leave changes in the working tree for the user to review and commit/push themselves.
12. Agents must not merge pull requests, create/update pull requests, or modify issue state unless the user explicitly authorizes that exact action. The no-commit/no-push rule above remains unconditional.

## 2. Sources of truth and conflict resolution

Consult, as relevant:

- `automaui.spec.v0.json` — v0 product scope.
- GitHub issue acceptance criteria and explicitly approved decisions — scope for the current task.
- `docs/ARCHITECTURE.md` and `docs/PROJECT-STRUCTURE.md` — architectural boundaries and project responsibilities.
- `docs/AUTOMATION-FORMAT.md` and `docs/schemas/` — automation package, manifest, and schema contracts.
- `docs/DEVELOPMENT.md` — supported build/test commands and repository testing conventions.
- Other relevant conceptual documents under `docs/`, including concurrency/filesystem and plugin-authoring guidance.
- Existing source, tests, public APIs, and established patterns — the implementation reality that must be checked against documentation.

If these sources disagree, do not choose silently. Determine which contract is authoritative for the task, explain the discrepancy, and update affected documentation/specification/acceptance criteria when authorized and necessary. A task description does not authorize breaking unrelated public or serialized contracts.

## 3. Product and architecture invariants

- AutoMAUI is the portable visual authoring/UI/orchestration experience; AutoSharp is the CLI/runtime; AutoCore owns shared contracts/domain; AutoSerialization owns format, manifest, graph, type, and serialization concerns; AutoPackages and AutoPackages.Abstractions own plugin/service package concerns.
- Keep the canonical automation representation independent of the visual editor. A visual graph library is a presentation/editing mechanism, not the canonical model.
- Do not introduce dependencies on MAUI, UI libraries, Cytoscape, GitHub Actions, Azure DevOps, GitLab, Jenkins, a specific CI provider, or concrete plugin implementations into provider-neutral contracts/domain layers.
- Keep project references acyclic and dependency directions explicit. Place each contract in the layer responsible for owning it.
- Preserve declarative plugin/service metadata. Reading a service declaration must not require loading arbitrary plugin assemblies or executing plugin code.
- Keep automation type identity distinct from CLR type identity, assembly identity, and NuGet package identity. Do not use assembly-qualified CLR names as canonical expression/automation type identifiers.
- Reuse the existing automation type system, compatibility checks, serializers, registries, and diagnostics where applicable.
- Do not conflate scripts, expressions, variables, configuration, secrets, service discovery, execution context, runtime execution, and reporting. Respect issue boundaries and roadmap; do not implement future concerns without explicit scope or demonstrated necessity.

## 4. Implementation quality

- Follow [`dotnet-coding-standards.md`](guidelines/dotnet-coding-standards.md), [`async-and-concurrency.md`](guidelines/async-and-concurrency.md), and [`nullability-and-types.md`](guidelines/nullability-and-types.md).
- Model invalid input and expected domain/validation failures with the project's structured diagnostics where appropriate; do not use broad exception handling to hide failures.
- Add structured logs at meaningful stages and decision points; do not mechanically log every source line or expose secrets/payloads.
- Validate data at trust boundaries. Nullable annotations and static typing do not validate untrusted JSON, files, package contents, or external inputs at runtime.
- Public APIs and serialized contracts require deliberate compatibility decisions and appropriate documentation/tests.

## 5. Testing and validation

- Follow [`testing-strategy.md`](guidelines/testing-strategy.md) and the exact commands/conventions in `docs/DEVELOPMENT.md`.
- Use xUnit.v3 with Microsoft.Testing.Platform. Use NSubstitute when a substitute is necessary. **FluentAssertions is forbidden**; use standard xUnit `Assert.*`.
- Tests must be deterministic and self-contained. Do not depend on real user files, ambient credentials, or live network feeds for unit tests.
- Add tests for success, invalid inputs, boundary/null cases, expected diagnostics/errors, cancellation, and regressions as relevant.
- Keep unit, integration, and end-to-end test claims distinct. Do not call a mocked test an integration test or an incomplete workflow an E2E test.
- Reuse the repository's existing coverage and quality gates; do not create competing gates without approval.

## 6. Logging, diagnostics, and security

- Follow [`logging-and-observability.md`](guidelines/logging-and-observability.md), [`error-handling-and-diagnostics.md`](guidelines/error-handling-and-diagnostics.md), and [`security-and-validation.md`](guidelines/security-and-validation.md).
- Preserve actionable context in diagnostics and logs while avoiding duplicate exception logging.
- Never commit credentials, tokens, secrets, personal data, or machine-specific private configuration.
- Treat archives, paths, package metadata, schemas, expressions, and external values as untrusted until validated.

## 7. Documentation and delivery

- Use `docs/` for conceptual project documentation and contracts; use `guidelines/` for enduring agent/developer implementation rules.
- Follow [`documentation-and-delivery.md`](guidelines/documentation-and-delivery.md).
- Before finishing, report files/behavior changed, validation commands actually run and their results, tests not run and why, known limitations, and documentation/contract decisions that need review.
- Keep the report concise but evidence-based. Do not claim that code, tests, or workflows were inspected if they were not.

## 8. Required workflow

1. **Orient:** inspect branch/status, issue, spec, relevant docs, source, and tests.
2. **Scope:** state intended behavior, boundaries, risks, and test plan for non-trivial changes.
3. **Implement:** make small, coherent changes that follow existing abstractions.
4. **Verify:** run targeted tests, then relevant broader build/test/coverage checks where feasible.
5. **Review:** inspect the complete diff, public/serialized compatibility, logs, nullability, cancellation, security, and tests.
6. **Deliver:** summarize evidence, gaps, and next steps without exceeding the user's authorization. Leave all changes uncommitted and do not push them.

These rules are repository-wide and are not specific to the branch where this file was introduced.
