# Issue #5 — Secrets

**Status:** Open — provider abstraction and initial implementation exist; SDK-backed adapter migration remains pending.

## Checklist

- [x] Define provider-independent secret references and declarations.
- [x] Define the runtime secret-resolution contract and provider abstraction.
- [x] Implement the initial HashiCorp Vault provider.
- [x] Define provider configuration/authentication without persisting credentials in automation packages or source control.
- [x] Define provider-independent CI/runtime secret injection semantics.
- [x] Define masking and logging rules so resolved secret values are never exposed in diagnostics, logs, reports, test output or workflow summaries.
- [x] Add unit and integration tests against Dockerized HashiCorp Vault.
- [x] Add serialization/security tests proving secret values never enter automation ZIPs or serialized manifests.
- [ ] Replace direct HTTP/API calls in the concrete Vault provider with a maintained, compatible .NET Vault SDK/client library.
- [ ] Verify SDK maintenance, .NET 10 compatibility, authentication, KV v1/v2 behavior, and license.
- [ ] Preserve `ISecretProvider`, the registry, masking/redaction, diagnostics and all current security invariants; SDK types must remain private to the adapter.
- [ ] Re-run real Docker Vault integration tests and the full build/test/coverage workflow.
