# AutoMAUI — Centralized Encrypted Secret Management

AutoMAUI replaces manual `.env` provider credential management and backend container recreation with a centralized, encrypted, dynamically resolved Secret Management architecture across Server, MAUI, Blazor WASM, and Console CLI.

## 1. Architecture Overview

- **Server-side Secret Store (`ISecretStore` / `EncryptedSecretStore`):**
  - Persists secrets in the `EncryptedSecrets` SQLite table (additive EF Core migration `20261219070000_AddEncryptedSecretStore`).
  - Plaintext secrets are **never** stored in SQLite, `ProviderAccountProfile.NonSecretConfigJson`, logs, telemetry, API responses, or exception messages.
- **Encryption & Durable Key Persistence (`DurableSecretKeyRing`):**
  - Every secret value is encrypted with authenticated **AES-256-GCM** using a fresh 96-bit CSPRNG nonce, 128-bit authentication tag, and Associated Authenticated Data (`AAD = "automaui-secret-v1:" + reference`) preventing ciphertext swapping across references.
  - A 256-bit Data Encryption Key (DEK) is wrapped at rest with a Key Encryption Key (KEK) derived via **HKDF-SHA256** from `AUTOMAI_SECRET_MASTER_KEY` (`SecretProtection:MasterKey`, falling back to `JWT_KEY` when omitted) and persisted in `SecretProtection:KeyDirectory` (`/data/keys/automaui-secret-keyring.json` in Docker).
  - ASP.NET Core Data Protection keys are also persisted in the same durable `/data/keys` volume (`FileSystemXmlRepository`).
  - **No ephemeral keys:** If an existing key ring cannot be unwrapped by the configured master key, the store fails explicitly rather than silently generating a new key and stranding existing encrypted secrets.
- **Dynamic Resolution (`ISecretReferenceResolver`):**
  - `secret:<name>` references are decrypted dynamically from `ISecretStore` on each execution without indefinite caching. Rotating a secret takes effect immediately with **zero server restart**.
  - Legacy `env:<VAR>` references remain fully supported for backward compatibility.
  - All provider lifecycle operations—including Google Colab `ProvisionAsync`, `GetStatusAsync`, `RefreshEndpointAsync`, and `TerminateAsync`, as well as RunPod—resolve the secret bound to `operation.ProviderProfileId` and **never** silently fall back to global legacy credentials (`AUTOMAI_COLAB_AUTH_B64`, `RUNPOD_API_KEY`) when a profile is bound.

## 2. Write-Only Secret Management API (`/api/v1/secrets`)

All endpoints require authentication and `[Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]`. Remote non-loopback write requests (`POST`, `PUT`, `DELETE`) require HTTPS when `SecretProtection:RequireHttpsForRemoteApi` is `true` (default).

| Method | Route | Behavior |
|---|---|---|
| `GET` | `/api/v1/secrets` | Lists non-secret metadata (`reference`, `provider`, `category`, `description`, `keyVersion`, timestamps). Never returns secret values. |
| `GET` | `/api/v1/secrets/{reference}` | Returns non-secret metadata for a single secret. |
| `POST` | `/api/v1/secrets` | Creates a new encrypted secret (write-only) and returns its stable `secret:...` reference and metadata. |
| `PUT` | `/api/v1/secrets/{reference}` | Updates/rotates an existing secret (write-only), incrementing `keyVersion` without recreating provider profiles or restarting the server. |
| `DELETE` | `/api/v1/secrets/{reference}` | Deletes a stored secret. |
| `POST` | `/api/v1/secrets/validate` | Validates any `secret:...` or legacy `env:...` reference without exposing its value. |

## 3. Migration from `AUTOMAI_COLAB_AUTH_B64` and Legacy `.env`

1. On startup, `SecretBootstrapMigrationService` idempotently imports configured legacy environment variables (`AUTOMAI_COLAB_AUTH_B64` → `secret:legacy.colab.auth`, `RUNPOD_API_KEY` → `secret:legacy.runpod.apikey`, `VASTAI_API_KEY`, `LAMBDA_API_KEY`, `KAGGLE_API_TOKEN`, `HF_TOKEN`, `AUTOMAI_INFERENCE_API_KEY`, `TUNNEL_TOKEN`) into `EncryptedSecrets`.
2. Existing secrets in the store are **never overwritten** on subsequent startups.
3. Legacy `env:` references on existing profiles continue working unchanged.
4. To complete migration for a Colab profile:
   - Open **Provider Profiles** or **Setup Wizard**, enter the base64 ADC JSON in the write-only credential field, and save. The server encrypts it under a stable reference (for example, `secret:colab.personal`) and binds it to the profile.
   - Click **Validate** to confirm resolution.
   - Remove `AUTOMAI_COLAB_AUTH_B64` from `.env` once all profiles reference `secret:...` keys.

## 4. Client Platform Security (`ISecretPreferences`)

| Host | Implementation | Local Staging Mechanism | Security Notes |
|---|---|---|---|
| **MAUI** | `MauiSecretPreferences` | `SecureStorage.Default` (Windows Credential Locker, macOS Keychain, Android KeyStore, iOS Keychain) | Never uses `Preferences` or plaintext files. |
| **Console CLI** | `ConsoleSecretPreferences` + `ConsoleOsSecretStore` | Windows DPAPI (`CryptProtectData`, CurrentUser) on Windows; `0600` user-restricted AES-256-GCM on Linux/macOS | Zero plaintext credential files on disk. |
| **Blazor WASM** | `WasmSecretPreferences` | Strictly in-memory (`InMemorySecretStore`) | Browser `localStorage` and `sessionStorage` are **never** used for secrets. Credentials are transmitted directly over HTTPS to `/api/v1/secrets` and cleared from memory immediately after submission or cancellation. Browser clients cannot provide OS-level at-rest secret persistence. |

## 5. Docker Backup & Recovery

Back up **both** of the following together (and store `AUTOMAI_SECRET_MASTER_KEY` in your password manager/vault):
1. `/data/automaui.db` (SQLite database containing `EncryptedSecrets` and `ProviderAccountProfiles`).
2. `/data/keys/` (durable key volume containing `automaui-secret-keyring.json` and ASP.NET Core Data Protection XML keys).

Restoring `automaui.db` without `/data/keys/` or with a different `AUTOMAI_SECRET_MASTER_KEY` will prevent decryption of previously stored secrets.
