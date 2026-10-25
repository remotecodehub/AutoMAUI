### Issue #5 — Secrets

**Status:** Implemented and locally validated on `feature/secrets`; PR pending.

- [x] Define secret references/declarations without persisting secret values in packages or source control.
- [x] Define the runtime secret-resolution contract.
- [x] Define local secret-provider integration.
- [x] Define CI/provider-independent injection.
- [x] Define masking and logging rules.
- [x] Add security-focused tests.

**Implementation Summary & Evidence:**
- **Provider-Independent Secret Model:** Implemented `SecretReference` and `AutomationSecretDeclaration` with URI/path parsing (`vault://path#key`, `vault/path#key`, `erp/key`), rejecting embedded secret values (`PKG082`), invalid names (`PKG080`), and duplicates (`PKG081`).
- **Runtime Secret-Resolution Contract:** Defined `ISecretProvider`, `SecretResolutionRequest`, `SecretResolutionResult`, and `ISecretProviderRegistry` (`SecretProviderRegistry`) for provider registration and default provider fallback.
- **Service Secret Store:** Implemented `AutomationSecretStore` satisfying `IServiceSecrets` with thread-safe in-memory caching, provider dispatch, required/missing checks, diagnostic tracking (`SEC001`–`SEC008`), and masking registration.
- **Masking & Observability:** Implemented `ISecretMasker`, `SecretMasker`, and `MaskingServiceLogger` redacting all registered secret values and provider tokens (length >= 3) across logs, diagnostics, and reports with `***`.
- **HashiCorp Vault Adapter:** Implemented `HashicorpVaultSecretProvider` and `HashicorpVaultConfiguration` for `hashicorp/vault:latest` (Vault 2.2 HTTP API) supporting KV v2/v1 engines, path normalization, key inference, token authentication, and status code mapping.
- **Docker Integration Tests:** Integrated real container testing against `hashicorp/vault:latest` via `Testcontainers` (4.16.0) with dynamic port binding, synthetic secret verification, 404/403 handling, network failure, and execution context masking without leaks.
- **Validation & Quality Gate Evidence:**
  - Automated tests: 1,269 / 1,269 passing (0 failed, 0 skipped).
  - 58 new tests across 6 dedicated test suites covering models, isolation, mocking, masking, real Docker Vault integration, and edge branches.
  - Overall solution coverage: 91.22% lines, 85.89% branches, 97.04% methods.
  - Per-assembly coverage:
    - `AutoCore`: 97.54% lines, 87.50% branches, 94.73% methods [PASS]
    - `AutoPackages`: 97.10% lines, 86.07% branches, 90.58% methods [PASS]
    - `AutoPackages.Abstractions`: 99.73% lines, 94.00% branches, 100.00% methods [PASS]
    - `AutoSerialization`: 90.10% lines, 85.59% branches, 97.94% methods [PASS]
  - All assemblies exceed the >= 85% line, branch, and method quality gates.

**Blocking dependencies:** #2's manifest declarations and #12's execution-context contract.

**Non-blocking follow-up:** Concrete CI-provider adapters may be added later; never store credentials in ZIPs or logs.
