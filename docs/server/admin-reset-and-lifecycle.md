# AutoMAUI Server — Authentication, Instance Lifecycle, and Root Administration

This document describes the operational architecture for:

1. Granular provider credential validation and Google Colab ADC renewal.
2. Authoritative GPU instance lifecycle management (`Connect`, `Disconnect`, `Archive`, `Reconcile`).
3. Root-only Server Administration (`/api/v1/admin` and `/admin` UI): granular reset, allowlisted runtime configuration, and safe host-supervisor container restart.

## 1. Provider Credential Validation & Google Colab ADC Renewal

- `POST /api/v1/provider-profiles/{id}/validate?verifyWithProvider=false|true` returns a structured `ProviderProfileValidationResult` containing `CredentialStatus` (`Valid`, `Disabled`, `Missing`, `Malformed`, `Expired`, `Revoked`, `RefreshFailed`, `Unauthorized`, `ProviderUnavailable`), `VerifiedWithProvider`, and `RecommendedAction`.
- For Google Colab profiles:
  - Local validation (`verifyWithProvider=false`) verifies that the profile's secret resolves from `ISecretStore` (or legacy `env:`) and contains valid ADC JSON (`authorized_user` with `client_id`, `client_secret`, and `refresh_token`, raw JSON or Base64-encoded).
  - Live provider verification (`verifyWithProvider=true`) performs an OAuth token refresh check against `https://oauth2.googleapis.com/token` without logging or exposing tokens, accurately classifying expired/revoked refresh tokens (`Revoked` / `Expired` / `RefreshFailed`) instead of falsely reporting HTTP 200 valid.
  - Credential renewal is performed directly in **Provider Profiles** via **Reauthenticate / Rotate**, storing the new ADC payload write-only into the encrypted server-side `ISecretStore` (`secret:...`) with immediate effect and no `.env` editing or container restart.

## 2. GPU Instance Lifecycle & Provider Capabilities

`GET /api/v1/provision/providers` exposes explicit lifecycle capability flags (`SupportsConnect`, `SupportsDisconnect`, `SupportsStopSuspend`, `SupportsResume`, `SupportsProgrammaticTermination`, `SupportsArchive`, `AuthMode`, `SupportedGpuTypes`, `SupportedTunnelModes`).

- **Google Colab** is an ephemeral interactive notebook runtime (`SupportsStopSuspend = false`, `SupportsResume = false`). AutoMAUI never invents unsupported pause/resume operations for Colab.
- **Connect (`POST /api/v1/provision/instances/{id}/connect`)**: Enforces a single active connected inference endpoint across all instances under a concurrency-safe gate (`SemaphoreSlim`).
- **Disconnect (`POST /api/v1/provision/instances/{id}/disconnect`)**: Locally detaches the active inference endpoint without terminating the remote cloud host or deleting its configuration.
- **Archive (`POST /api/v1/provision/instances/{id}/archive?forceLocalRemoval=false|true`)**: Safely removes failed, terminated, or stale local records from active views while preserving audit history and reporting `RemoteCleanupVerified`.
- **Reconcile (`POST /api/v1/provision/reconcile`)**: Inspects active instances against provider status and marks unreachable/stale records accurately.

## 3. Root-Only Administrative Operations (`/api/v1/admin`)

All endpoints under `/api/v1/admin` require `[Authorize(Roles = "Root")]`. Non-Root users receive HTTP `403 Forbidden`, and the `/admin` UI navigation entry is hidden from non-Root sessions.

### 3.1 Granular Reset (`POST /api/v1/admin/reset`)

- Supports `DryRun = true` (default) to preview per-scope affected record counts before any mutation.
- Requires `ConfirmDestructive = true` when executing (`DryRun = false`).
- Supported scopes: `ProviderProfiles`, `ProviderSecrets`, `AuthSessions`, `ApiKeys`, `ProvisionedInstances`, `RuntimeConfiguration`, `WorkflowState`, and `CompleteReset`.
- Always preserves the durable encryption key ring (`/data/keys`), SQLite database file (`automaui.db`), Docker volumes, GGUF models, and Root user account.

### 3.2 Allowlisted Runtime Configuration (`GET/POST/PUT /api/v1/admin/config`)

- Only explicitly allowlisted keys (`Inference:*`, `Provisioning:Default*`, `Provisioning:Cloudflare:*`, `Smtp:*`, `Logging:LogLevel:Default`, `Server:ShutdownTimeoutSeconds`) can be modified.
- Non-secret overrides are persisted in SQLite (`RuntimeConfigurationOverrides`).
- Secret keys (`Inference:ApiKey`, `Provisioning:Cloudflare:TunnelToken`, `Smtp:Password`) are write-only, always masked as `"********"` in responses, persisted encrypted in `ISecretStore`, and never written to SQLite plaintext or audit logs.

### 3.3 Safe Container Restart Architecture (`GET /api/v1/admin/restart/status`, `POST /api/v1/admin/restart`)

- **Security boundary:** The `AutoMAUI.Server` container NEVER mounts `/var/run/docker.sock` and NEVER executes arbitrary shell or Docker CLI commands.
- Safe restarts are delegated to a narrowly scoped, host-side deployment supervisor configured via:
  - `AUTOMAI_SUPERVISOR_URL` (must be `https://` or loopback `http://127.0.0.1` / `localhost`)
  - `AUTOMAI_SUPERVISOR_TOKEN` (shared bearer secret, never logged)
- Requests carry a correlation ID (`X-AutoMAUI-Correlation-Id`), UTC timestamp (`X-AutoMAUI-Timestamp-Utc`), concurrency guard (rejecting overlapping restarts with HTTP `409 Conflict`), and are recorded in the security audit trail.
- When the host supervisor is not configured, `GET /api/v1/admin/restart/status` reports `SupervisorConfigured = false` with actionable setup guidance.
