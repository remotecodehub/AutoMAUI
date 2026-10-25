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
