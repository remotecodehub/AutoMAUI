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
