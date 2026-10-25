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
