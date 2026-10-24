---
name: automaui-issue-implementation
description: "Implement a scoped AutoMAUI GitHub issue end-to-end, including code, tests, documentation, reports, and CI integration while respecting repository boundaries."
---

# AutoMAUI issue implementation

Use this skill when implementing a specific AutoMAUI issue, not merely discussing it.

1. Read root `AGENTS.md`, relevant `guidelines/`, the complete issue body/checklist/comments, `docs/ROADMAP.md`, product spec, architecture/format docs, and related source/tests.
2. Inspect the current branch and working tree. Trace existing implementations and test/report/CI paths before editing; do not trust summaries or assume checklist status is accurate.
3. Translate every acceptance criterion into a small implementation/test matrix. Identify blocking dependencies and explicitly exclude future issues.
4. Reuse canonical contracts and abstractions. Avoid parallel models, duplicate diagnostics, unrelated refactors, and speculative functionality.
5. Implement the complete issue within its scope. Add deterministic tests for success, invalid input, boundaries/nulls, diagnostics, serialization compatibility, cancellation, and regressions as relevant.
6. Update conceptual docs and `docs/ROADMAP.md` only where implementation/dependency/status facts actually change. Do not modify GitHub issue state.
7. Run targeted tests and the repository's supported build-test script; inspect TRX, Cobertura, aggregate reports, and test/coverage gates. Integrate new tests into existing scripts/workflows rather than creating a competing pipeline.
8. If changing workflow summary output, preserve all existing sections and append only new, evidence-based metrics. Do not duplicate ReportGenerator or existing coverage/test summary logic.
9. Review the diff against each criterion. Report commands and actual results, test totals, coverage changes, artifacts, blockers, and remaining gaps.
10. Never commit or push. Leave changes for user review. Do not create/merge PRs or edit issue state.
