# AutoMAUI — Google Colab Execution Fixes & Self-Hosted Inference Provider

## 1. Google Colab Notebook Execution Fixes (`COLAB_NOTEBOOK_EXECUTION_FAILED`)

### Root Causes Identified
1. **Remote kernel missing `--env` credentials:** `ColabNotebookComputeProvider` previously passed `HF_TOKEN` and `AUTOMAI_COLAB_API_KEY` only in the local child process environment of `colab exec` instead of forwarding them via `--env KEY=VALUE` flags to the remote Google Colab kernel. Cell 2 (`automaui-colab-config`) immediately threw `RuntimeError: Required credentials are missing`.
2. **Manual shutdown cell executed automatically:** `ColabNotebookComputeProvider` passed the raw notebook including Cell 8 (`automaui-colab-shutdown`), which terminated `cloudflared` and `llama-server` right after startup.
3. **Hardcoded model parameters & dependency ordering:** Cell 2 ignored `HF_REPO_ID`, `HF_FILENAME`, `AUTOMAI_CONTEXT_SIZE`, and `AUTOMAI_GPU_LAYERS`; Cell 3 imported `requests` before `pip install`; Cell 6 referenced `pathlib` without importing it; Cell 7 checked stale `AUTOMAI_COLAB_ENDPOINT` before fresh `PUBLIC_URL` and failed fast on transient Cloudflare HTTP `502`/`503`/`530` propagation errors; residual `llama-server`/`cloudflared` processes were not cleaned up before re-runs.

### Corrections Implemented
- `docs/server/colab/automaui_gguf_inference.ipynb`:
  - Cell 2 reads `HF_TOKEN`, `AUTOMAI_COLAB_API_KEY`, `HF_REPO_ID`, `HF_FILENAME`, `HF_REVISION`, `AUTOMAI_CONTEXT_SIZE`, and `AUTOMAI_GPU_LAYERS` dynamically.
  - Cell 3 installs `requests` and `huggingface_hub` before importing them, terminates residual processes (`pkill`), and supports both CUDA prebuilt binaries and Ubuntu x64 CPU fallback.
  - Cells 5 & 6 cleanly terminate prior `llama-server`/`cloudflared` processes for idempotent re-execution and sanitize logs.
  - Cell 7 prefers freshly generated `PUBLIC_URL` over stale environment variables and retries transient DNS/Cloudflare propagation statuses (`408`, `429`, `502`, `503`, `504`, `520`–`524`, `530`) for up to 18 attempts while failing fast on `401`/`403`.
- `ColabNotebookComputeProvider.cs` & `InferenceProvisioningService.cs`:
  - Generates a temporary execution notebook copy with `automaui-colab-shutdown` stripped.
  - Forwards credentials and model settings via `--env` without logging secrets.
  - Emits `[CELL:<id>]`-driven failure classification (`COLAB_AUTH_INVALID`, `COLAB_DEPENDENCY_MISSING`, `COLAB_MODEL_DOWNLOAD_FAILED`, `COLAB_SERVER_STARTUP_FAILED`, `COLAB_TUNNEL_FAILED`, `COLAB_DNS_OR_READINESS_FAILED`) and preserves secret-redacted `OutputArtifactsSummary` on failure.

## 2. Self-Hosted OpenAI-Compatible Inference Provider (`IInferenceProvider`)

Self-Hosted is implemented as a first-class `IInferenceProvider` (NOT an `IComputeProvider`), supporting `llama.cpp`, `vLLM`, `LM Studio`, and `Ollama` (OpenAI-compatible `/v1` API).

### Architecture & Security
- **Domain:** `SelfHostedInferenceProfile`, `SelfHostedBackendKind`, `SelfHostedProfileStatus`.
- **Persistence:** Additive migration `20261220010000_AddSelfHostedInferenceProfiles` (`SelfHostedInferenceProfiles` table stores strictly non-secret metadata and `SecretReference`; plaintext API keys are NEVER stored in the profile table).
- **Encrypted Secret Store:** Optional or required API keys are stored write-only under `secret:selfhosted.<profileId>` via `ISecretStore` and resolved dynamically at inference/validation time with strict per-profile isolation.
- **SSRF Protection (`SsrfSafeSelfHostedEndpointValidator`):**
  - Unconditionally blocks non-HTTP(S) schemes, embedded userinfo credentials, cloud metadata hosts/IPs (`169.254.169.254`, `fd00:ec2::254`, `metadata.google.internal`, `metadata.azure.com`), link-local, multicast, and unspecified addresses.
  - Blocks loopback and RFC1918/ULA private addresses unless `AllowPrivateNetwork = true` is explicitly enabled on the profile.
  - Re-validates DNS on every request and blocks HTTP 3xx redirects (`AllowAutoRedirect = false`).
- **Strict Single-Model Discovery:**
  - `POST /api/v1/inference/self-hosted/{id}/validate` queries `/v1/models` (or `/models` when base URL ends with `/v1`).
  - Automatically accepts and records `DiscoveredModelId` (read-only) ONLY when **exactly one** usable model is returned.
  - Returns explicit errors for zero models (`SELF_HOSTED_NO_MODELS_FOUND`) or multiple models (`SELF_HOSTED_MULTIPLE_MODELS_FOUND`).
- **Dynamic Active Provider Switching:**
  - `DynamicInferenceProviderRouter` switches between a connected `SelfHostedInferenceProvider` and the baseline `IInferenceProvider` dynamically without restarting the server and without automatic fallback to other providers.
  - Existing `/api/inference/status`, `/api/inference/warmup`, `/api/inference/chat`, and Inference Chat UI consume the active Self-Hosted provider transparently.
