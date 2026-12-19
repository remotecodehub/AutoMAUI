# AutoMAUI Server — Identity, RBAC, Provider Profiles, and Operational Setup

This document describes the authentication, authorization, multi-account provider profile, Cloudflare Named Tunnel, native health check, and local startup infrastructure implemented in `AutoMAUI.Server`.

## 1. ASP.NET Core Identity & Authentication

`AutoMAUI.Server` uses ASP.NET Core Identity backed by the existing SQLite database (`automaui.db`) through the additive EF Core migration `20261219060000_AddIdentityRbacProfilesAndAudit`.

- **User model:** `ApplicationUser : IdentityUser` adds `IsEnabled`, `MustChangePassword`, `EmailVerifiedAtUtc`, `CreatedAtUtc`, `LastLoginAtUtc`, `LastPasswordChangeAtUtc`, `IsSystemAccount`, and `DisplayName` without duplicating Identity's native password, lockout, email-confirmation, or two-factor fields.
- **Password & lockout policy:** Minimum 12 characters with uppercase, lowercase, digit, and symbol; lockout triggers for 15 minutes after 5 failed attempts.
- **Authentication schemes:**
  - **JWT Bearer (`Bearer`):** Issued by `POST /api/v1/auth/login` (and `POST /api/v1/auth/2fa/login-confirm`) signed with HMAC-SHA256 using `JWT_KEY` (512-bit Base64 recommended). Carries user ID, email, assigned roles, and effective `permission` claims. Never embeds secrets.
  - **Scoped API Key (`ApiKey`):** Presented via the `X-Api-Key` header (`amk_...`). Stored strictly as a SHA-256 hex digest (`ApiKeys.KeyHash`); plaintext keys are disclosed once on creation (`POST /api/v1/api-keys`), scoped to explicit permissions, and immediately rejected upon expiration or revocation.

### Authentication Endpoints (`/api/v1/auth`)

| Method | Route | Access | Purpose |
|---|---|---|---|
| `POST` | `/api/v1/auth/register` | Anonymous (rate-limited) | Registers an unverified account (`Viewer` role) and sends an email verification token via SMTP. |
| `POST` | `/api/v1/auth/verify-email` | Anonymous (rate-limited) | Confirms email address using the Identity verification token. |
| `POST` | `/api/v1/auth/login` | Anonymous (rate-limited) | Authenticates verified, enabled accounts; issues JWT or initiates an email-based 2FA challenge. |
| `POST` | `/api/v1/auth/2fa/login-confirm` | Anonymous (rate-limited) | Verifies the single-use challenge token and email OTP to issue a JWT. |
| `POST` | `/api/v1/auth/2fa/request` | Authenticated | Sends an email OTP to confirm enabling email-based 2FA. |
| `POST` | `/api/v1/auth/2fa/confirm` | Authenticated | Confirms the activation OTP and enables email-based 2FA. |
| `POST` | `/api/v1/auth/2fa/disable` | Authenticated | Disables email-based 2FA after re-verifying the current password. |
| `POST` | `/api/v1/auth/forgot-password` | Anonymous (rate-limited) | Dispatches a password reset token via SMTP without revealing account existence. |
| `POST` | `/api/v1/auth/reset-password` | Anonymous (rate-limited) | Resets password using a valid Identity reset token. |
| `POST` | `/api/v1/auth/change-password` | Authenticated | Changes password and clears `MustChangePassword`. |
| `GET` | `/api/v1/auth/me` | Authenticated | Returns the authenticated user's non-secret profile summary. |

## 2. RBAC Roles and Permission Policies

All 8 canonical roles and 34 granular permissions (`AutoMauiPermissions`) are seeded idempotently on startup:

1. `Root` — Holds **every** permission; protected from demotion, role removal, or disabling through ordinary endpoints.
2. `Administrator` — User/role management (non-Root), API keys, configuration, audit, and operational oversight.
3. `InfrastructureManager` — Compute provisioning, Cloudflare tunnel, health, and configuration management.
4. `ProviderManager` — Multi-account provider profile CRUD, validation, and default selection.
5. `ModelManager` — GGUF model discovery, configuration, and Hugging Face downloads.
6. `WorkflowManager` — Workflow authoring, proposals, approvals, custom manifests, and execution.
7. `Operator` — Operational execution of workflows, inference warm-up/chat, and instance monitoring.
8. `Viewer` — Read-only access to workflows, manifests, models, inference status, and provisioned instances.

## 3. Idempotent First-Run Root Bootstrap & SMTP

On startup (`InitializeAutoMauiDatabaseAsync`), `IdentityBootstrapService.BootstrapAsync` seeds all roles/permission claims and checks whether a `Root` user exists:

- If a `Root` user already exists, bootstrap skips idempotently and **never** recreates or resets passwords.
- If no `Root` user exists and `SEED_USER_EMAIL` is set, a 24-character CSPRNG temporary password is generated, the `Root` account is created with `MustChangePassword = true`, and credentials are delivered via TLS/STARTTLS SMTP (`SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASS`).
- If SMTP delivery fails while `BootstrapAdmin:RequireEmailDeliveryOnBootstrap` is `true` (default), the created user is rolled back cleanly so no uncommunicated Root account is left behind. Temporary passwords are never logged.

## 4. Multi-Account Provider Profiles (`/api/v1/provider-profiles`)

Users may configure multiple independent accounts per provider (for example, `Colab Personal`, `RunPod Primary`, `RunPod Secondary`, `Kaggle Experimental`).

- Profiles store only non-secret metadata and an external secret reference (for example, `env:RUNPOD_API_KEY_ALT`). Raw secrets are never stored in SQLite or returned in API responses.
- `POST /api/v1/provision` accepts an optional `providerProfileId` bound to `ProvisioningOperation.ProviderProfileId`.
- **Strict isolation and no fallback:** If the selected profile is disabled, belongs to a different provider, or its external secret reference is missing, provisioning fails explicitly. AutoMAUI never performs automatic account rotation, fallback across accounts, or quota aggregation.
- Deleting a profile preserves historical `ProvisioningOperation` records and does not terminate external cloud resources.

## 5. Cloudflare Named Tunnel (`/api/v1/configuration/tunnel`)

- Uses `TUNNEL_TOKEN` (also honoring `CLOUDFLARE_TUNNEL_TOKEN`) and the existing `CLOUDFLARE_TUNNEL_HOSTNAME`.
- `GET /api/v1/configuration/tunnel` and `PUT /api/v1/configuration/tunnel` expose/update only non-secret configuration; `TUNNEL_TOKEN` is never accepted via HTTP or returned in responses.
- Silent fallback to Quick Tunnel is disabled in `Production`.

## 6. Native Health Checks & 15-Stage Progressive Setup

- `GET /health/live` — Liveness probe (`self`).
- `GET /health/ready` — Readiness probe (`readiness`, `server_configuration`, `database`, `identity_persistence`, `inference_provider`, `model_availability`).
- `GET /health` — Full subsystem health report including `security_configuration`, `provider_profiles`, `cloudflare_tunnel`, and `provisioning_subsystem`. In `Production`, anonymous callers receive summary statuses with internal details redacted.
- `GET /api/v1/setup/status` — Authenticated 15-stage progressive first-run setup checklist (zero secrets).

## 7. Local Startup (`start.ps1` & `.env`)

Copy `.env.example` to `.env` (never commit `.env`), configure `JWT_KEY`, `SEED_USER_EMAIL`, and `SMTP_*`, and start the server from Windows PowerShell 7+:

```powershell
pwsh ./start.ps1
```

`start.ps1` loads `.env` without overriding existing shell environment variables, validates critical variables without printing any secret values, preserves the existing SQLite connection string in `appsettings.json`, launches `AutoMAUI.Server`, prints the API and health URLs, handles `Ctrl+C` cleanly, and propagates the server exit code.
