# AutoMAUI Server — Portable GPU Inference Infrastructure (Stage 09.01)

This guide documents AutoMAUI's portable Docker-based GPU inference runtime, multi-provider compute provisioning (Google Colab, RunPod, Vast.ai, Lambda Cloud), Hugging Face GGUF provisioning, Cloudflare Tunnel modes, `ProvisionController` REST API, and comprehensive inference health checks.

## 1. Architecture Overview

AutoMAUI separates four distinct concerns across the existing five-project Server architecture:

1. **Compute Provider (`IComputeProvider`)**: Provisions, monitors, refreshes endpoints, and terminates compute resources (`GoogleColab`, `RunPod`, `VastAi`, `LambdaCloud`).
2. **Inference Provider (`IInferenceProvider`)**: Communicates with an already available OpenAI-compatible inference endpoint (existing Stage 05/06 contract).
3. **Inference Runtime (`docker/Dockerfile` + `llama-server`)**: Executes GGUF models on NVIDIA GPUs and exposes `/v1/models` and `/v1/chat/completions` with Bearer authentication.
4. **Notebook Provider (`ColabNotebookComputeProvider`)**: Preserves Google Colab as a first-class notebook-based provider reusing `docs/server/colab/automaui_gguf_inference.ipynb` and `scripts/start.sh`.

## 2. Portable Multi-Role Docker Image

Location: `docker/Dockerfile` (with `.dockerignore`, `docker/entrypoint.sh`, `docker/docker-compose.yml`).

- **Multi-stage build (`linux/amd64`)**:
  - `server-build`: Publishes `AutoMAUI.Server` (.NET 11, aligned with `global.json` SDK `11.0.101`).
  - `dotnet-runtime`: Supplies the .NET 11 ASP.NET Core runtime (`mcr.microsoft.com/dotnet/aspnet:11.0.1`) without shipping the SDK.
  - `binary-fetch`: Downloads pinned official `ggml-org/llama.cpp` precompiled CUDA 12.8 and Vulkan `llama-server` bundles plus official `cloudflared` (no C++/CUDA source compilation).
  - `runtime`: Combines `nvidia/cuda:12.8.1-runtime-ubuntu24.04`, .NET 11 ASP.NET Core runtime, `AutoMAUI.Server`, co-located `/app/llama/cuda/` and `/app/llama/vulkan/` binaries/plugins, Vulkan runtime libraries, `cloudflared`, and `entrypoint.sh`.
- **No weights or secrets in layers**: `.dockerignore` excludes `*.gguf`, `.env`, and `*.db`.
- **Two roles via `AUTOMAI_CONTAINER_ROLE`**:
  - `api`: Runs `AutoMAUI.Server` without requiring a GPU (`HEALTHCHECK` probes native ASP.NET Core `/health/ready`).
  - `inference`: Selects the inference backend once at startup via `AUTOMAI_INFERENCE_BACKEND=cuda|vulkan` (or `--backend cuda|vulkan`, defaulting to `cuda`), validates GPU availability, resolves a provisioned local GGUF model (or delegates download via `AUTOMAI_API_URL` to `/api/v1/models/download`), starts `llama-server` with `LLAMA_API_KEY` env auth, optionally starts `cloudflared`, and exposes `/v1/models` + `/v1/chat/completions`.

### Build & Run Examples

```bash
# Build portable image (linux/amd64)
docker build --platform linux/amd64 -f docker/Dockerfile -t automaui-inference:latest .

# Run API role directly without Docker (Scalar enabled explicitly in Production)
AUTOMAI_SCALAR_ENABLED=true ASPNETCORE_ENVIRONMENT=Production \
  dotnet run --project src/server/AutoMAUI.Server --urls "http://0.0.0.0:5055"

# Run API role in Docker (CPU-only; Scalar disabled by default in Production, opt-in via AUTOMAI_SCALAR_ENABLED=true)
docker run -d --name automaui-api -p 5055:8080 \
  -v automaui-models:/models \
  -e AUTOMAI_CONTAINER_ROLE=api \
  -e AUTOMAI_SCALAR_ENABLED=false \
  -e RUNPOD_API_KEY="<your-runpod-key>" \
  -e HF_TOKEN="<your-hf-token>" \
  -e AUTOMAI_INFERENCE_API_KEY="<your-inference-key>" \
  automaui-inference:latest

# Run Inference role (NVIDIA GPU, default CUDA backend + Quick Tunnel)
docker run -d --gpus all --name automaui-gpu -p 8080:8080 \
  -v automaui-models:/models \
  -e AUTOMAI_CONTAINER_ROLE=inference \
  -e AUTOMAI_INFERENCE_BACKEND=cuda \
  -e AUTOMAI_API_URL="http://automaui-api:8080" \
  -e HF_FILENAME="qwen2.5-1.5b-instruct-q4_k_m.gguf" \
  -e AUTOMAI_INFERENCE_API_KEY="<your-inference-key>" \
  -e AUTOMAI_TUNNEL_MODE=quick \
  automaui-inference:latest
```

## 3. Environment Variables & Secrets

All secrets are injected via environment variables or provider secret managers — never via CLI arguments, Dockerfile `ARG`/`ENV`, logs, or SQLite records:

- **Runtime**: `AUTOMAI_CONTAINER_ROLE` (`api|inference`), `AUTOMAI_INFERENCE_BACKEND` (`cuda|vulkan`, startup-only, defaults to `cuda`), `AUTOMAI_SCALAR_ENABLED` (`true|false`, defaults to `false` in Production and `true` in Development), `AUTOMAI_SERVER_HOST`, `AUTOMAI_SERVER_PORT`, `AUTOMAI_STARTUP_TIMEOUT`, `AUTOMAI_LOG_LEVEL`, `AUTOMAI_ALLOW_CPU_FALLBACK`.
- **Native Health Checks**: `GET /health/live` (`self`) and `GET /health/ready` (`readiness`, `server_configuration`, `inference_provider`, `model_availability`) report granular operational states (`unconfigured`, `configured`, `unavailable`, `unhealthy`, `ready`) without exposing credentials.
- **Model Management API (`/api/v1/models`)**: `GET /status`, `GET /local`, `PUT /config`, `POST /download`, and `POST /download/cancel` own GGUF model discovery, configuration, authenticated Hugging Face downloads (`HF_TOKEN` sent via `Authorization: Bearer`, atomic `.part` verification, cache reuse), and progress tracking.
- **Scalar REST API Documentation (`/scalar` & `/openapi/v1.json`)**: Powered by `Scalar.AspNetCore` reusing native ASP.NET Core OpenAPI generation. When `AUTOMAI_SCALAR_ENABLED=false` (the Production default), neither `/scalar` nor `/openapi/v1.json` is mapped. Invalid non-boolean values fail fast at startup.
- **Inference**: `AUTOMAI_INFERENCE_API_KEY`, `AUTOMAI_MODEL_PATH`, `AUTOMAI_MODELS_DIR`, `AUTOMAI_CONTEXT_SIZE`, `AUTOMAI_GPU_LAYERS`.
- **Hugging Face**: `HF_TOKEN`, `HF_REPO_ID`, `HF_FILENAME`, `HF_REVISION`.
- **Cloudflare Tunnel**: `AUTOMAI_TUNNEL_MODE` (`none|quick|named`), `CLOUDFLARE_TUNNEL_TOKEN` (passed via `TUNNEL_TOKEN` env var), `CLOUDFLARE_TUNNEL_NAME`, `CLOUDFLARE_TUNNEL_HOSTNAME`.
- **Google Colab**: `AUTOMAI_COLAB_API_KEY`, `AUTOMAI_COLAB_AUTH_B64`, `AUTOMAI_COLAB_ENDPOINT`, `AUTOMAI_COLAB_SESSION`, `AUTOMAI_COLAB_GPU`.
- **External Providers**: `RUNPOD_API_KEY`, `VASTAI_API_KEY`, `LAMBDA_API_KEY`, `Provisioning__LambdaCloud__SshKeyName`.

## 4. Provider Workflows & Limitations

- **Google Colab (`GoogleColab`)**: First-class notebook provider reusing `docs/server/colab/automaui_gguf_inference.ipynb` and `scripts/start.sh` (`--status`/`-s`, `--reset`, preserving `HF_TOKEN` & `AUTOMAI_COLAB_API_KEY`). Validates ADC credentials and all 6 required notebook cell IDs before calling `colab --auth=adc`. Sessions are ephemeral and subject to Colab GPU quotas (returns `COLAB_GPU_QUOTA_EXHAUSTED` rather than looping indefinitely).
- **RunPod (`RunPod`)**: Container-native GPU pods via RunPod REST API v1 (`POST /pods`, `GET /pods/{id}`, `DELETE /pods/{id}`) deploying the portable inference image with persistent `/models` volume and direct proxy or Cloudflare Tunnel exposure.
- **Vast.ai (`VastAi`)**: Marketplace offer discovery (`POST /bundles/` filtered by GPU, VRAM, and `MaxHourlyPriceUsd`) + container creation (`PUT /asks/{offerId}/`) reusing the same portable Docker image.
- **Lambda Cloud (`LambdaCloud`)**: VM-based GPU provisioning via Lambda Cloud REST API v1 (`POST /instance-operations/launch`, `GET /instances/{id}`, `POST /instance-operations/terminate`). Requires a pre-registered SSH key (`Provisioning:LambdaCloud:SshKeyName`); because Lambda provisions VMs rather than container pods directly, the portable Docker image runs on the launched VM.
- **Kaggle Notebooks (`Kaggle`)**: Free, quota-limited batch/notebook GPU compute provider (see Section 6 below). Does **not** expose a persistent live HTTP inference endpoint or tunnel.

### Long-Running Manual Sessions & Cost Control

AutoMAUI does **not** automatically terminate intentionally long-running manual GPU sessions (`MaxLifetimeMinutes` and `IdleTimeoutMinutes` are `null`/disabled by default). No provider guarantees a permanent free GPU tier — always call `POST /api/v1/provision/instances/{id}/terminate` when finished to avoid orphaned billable GPU resources.

## 5. `ProvisionController` REST API (`/api/v1/provision`)

| Method | Endpoint | Purpose |
|---|---|---|
| `POST` | `/api/v1/provision` | Provision an inference instance (`GoogleColab`, `RunPod`, `VastAi`, `LambdaCloud`) |
| `GET` | `/api/v1/provision/instances` | List all tracked inference instances |
| `GET` | `/api/v1/provision/instances/active` | List active (non-failed, non-terminated) instances |
| `GET` | `/api/v1/provision/instances/{instanceId}` | Retrieve detailed operation/instance metadata |
| `GET` | `/api/v1/provision/instances/{instanceId}/colab` | Retrieve Colab session/notebook status without re-provisioning |
| `GET` | `/api/v1/provision/endpoint` | Retrieve the currently active, ready inference endpoint |
| `GET` | `/api/v1/provision/health` | Execute comprehensive `/v1/models` + generation smoke-test sweep across all active instances |
| `GET` | `/api/v1/provision/health/latest` | Retrieve the latest cached aggregate health report |
| `GET` | `/api/v1/provision/instances/{instanceId}/health` | Execute comprehensive health check for one instance |
| `POST` | `/api/v1/provision/instances/{instanceId}/terminate` | Explicitly terminate an instance or Colab session |
| `POST` | `/api/v1/provision/instances/{instanceId}/retry` | Safely retry a failed/unhealthy provisioning operation |
| `POST` | `/api/v1/provision/instances/{instanceId}/refresh-endpoint` | Refresh endpoint metadata from the provider |

### Sample Health Check Response (`GET /api/v1/provision/health`)

```json
{
  "aggregateStatus": "Degraded",
  "checkedAtUtc": "2026-12-19T17:30:00Z",
  "healthyCount": 1,
  "totalCheckedCount": 2,
  "instances": [
    {
      "instanceId": "00000000-0000-0000-0000-000000000001",
      "provider": "RunPod",
      "providerResourceId": "pod-rp-99",
      "gpuType": "NVIDIA GeForce RTX 4090",
      "modelRepoId": "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
      "modelFilename": "qwen2.5-1.5b-instruct-q4_k_m.gguf",
      "modelAvailable": true,
      "runtimeStatus": "Ready",
      "endpointAvailable": true,
      "tunnelStatus": "Connected",
      "authenticationStatus": "Valid",
      "modelsEndpointSucceeded": true,
      "identifiedModelId": "qwen2.5-1.5b-instruct-q4_k_m.gguf",
      "smokeTestSucceeded": true,
      "latencyMilliseconds": 42.5,
      "operationalState": "Ready"
    }
  ]
}
```

## 6. Kaggle Notebooks Free GPU Provider (Stage 09.02)

Kaggle Notebooks is supported as a first-class, free-tier, quota-limited batch/notebook compute provider (`ComputeProviderKind.Kaggle`) independent of Google Colab.

### Account & Authentication Setup

1. Create a Kaggle account and verify phone/account eligibility for free GPU quotas on Kaggle.
2. Generate an API token in Kaggle Account Settings (`KAGGLE_API_TOKEN`) or configure `~/.kaggle/access_token` (legacy `~/.kaggle/kaggle.json` is also detected when supported by the installed CLI).
3. Inject secrets strictly via environment variables (never in SQLite, notebook source, or CLI arguments):
   - `KAGGLE_API_TOKEN` — Official Kaggle API token.
   - `KAGGLE_USERNAME` — Kaggle owner username.
   - `AUTOMAI_KAGGLE_KERNEL` — Target kernel slug (`owner/slug` or `slug` combined with `KAGGLE_USERNAME`).
   - `AUTOMAI_KAGGLE_ACCELERATOR` — Preferred accelerator (`NvidiaTeslaT4`, `NvidiaL4`, `NvidiaH100`, `None`, `Cpu`).
   - `AUTOMAI_KAGGLE_EXECUTION_TIMEOUT_SECONDS` — Bounded execution timeout (`30`–`3600`, default `600`).

### Verified Official Kaggle CLI Contract (`Kaggle CLI 2.2.5`)

AutoMAUI invokes only verified Kaggle CLI 2.2.5 commands:

- Read-only authentication check: `kaggle kernels list --mine --page-size 1`
- **Interactive mode** (`KaggleExecutionMode.Interactive`): `kaggle kernels push -p <staging-dir> --no-run [--accelerator <ACC>]` — performs a Quick Save without running cells and returns `notebookUrl` (`https://www.kaggle.com/code/<owner>/<slug>`) so the user can open and start it in Kaggle's web UI.
- **Programmatic mode** (`KaggleExecutionMode.Programmatic`): `kaggle kernels push -p <staging-dir> -t <timeout> [--accelerator <ACC>]` — pushes and executes the batch notebook, polls status with `kaggle kernels status <owner>/<slug>`, and retrieves outputs from `/kaggle/working` with `kaggle kernels output <owner>/<slug> -p <dir> -q -o`.
- **Termination limitation:** Kaggle CLI 2.2.5 does not provide a non-destructive `stop`/`cancel` command for an in-progress run (only `kaggle kernels delete`, which permanently deletes the kernel). AutoMAUI therefore never invokes `delete`; calling `POST /api/v1/provision/instances/{id}/terminate` marks the local provisioning record `Terminated` and instructs the user to stop any active run in the Kaggle web UI if needed.

### Notebook Template & Batch Outputs

Template: `docs/server/kaggle/automaui_gguf_inference.ipynb` (PyTorch-free, lightweight `llama.cpp`, optional `HF_TOKEN` via Kaggle Secrets `UserSecretsClient`, writes structured metadata and smoke-test results to `/kaggle/working/automaui_inference_result.json`).

### Live Endpoint & Quota Limitations

- **No live HTTP endpoint:** Kaggle Notebooks is strictly a batch/notebook workload. AutoMAUI never fabricates an `InferenceEndpoint`, never uses Cloudflare Tunnel / ngrok / reverse SSH, never marks a completed Kaggle run as `Ready`, and `GET /api/v1/provision/endpoint` never returns a Kaggle notebook URL. Completed runs transition to `Completed`.
- **Free-tier quota & availability:** GPU quotas and accelerator allocation are subject to Kaggle platform policies and capacity. AutoMAUI never assumes a guaranteed number of free GPU hours and never generates keep-alive or heartbeat traffic.
- Provider characteristics are exposed programmatically via `GET /api/v1/provision/providers`.



## 7. Provider Profiles, Cloudflare Named Tunnel, and Authentication

All `/api/v1/provision` endpoints now require authentication (JWT Bearer or `X-Api-Key`) and the matching RBAC permission. See [identity-rbac-setup.md](identity-rbac-setup.md).

- **Provider profiles:** `POST /api/v1/provider-profiles` stores multiple accounts per provider (non-secret metadata plus an external secret reference such as `env:RUNPOD_API_KEY_ALT`). Pass `providerProfileId` to `POST /api/v1/provision` to select one explicitly. If no id is given, an enabled default profile for the provider is used when one exists. There is no automatic fallback, account rotation, or quota aggregation: a disabled, mismatched, or unresolved profile fails the request. Deleting a profile keeps historical operations and does not terminate cloud resources.
- **Cloudflare Named Tunnel:** set `TUNNEL_TOKEN` (or `CLOUDFLARE_TUNNEL_TOKEN`) and `CLOUDFLARE_TUNNEL_HOSTNAME`. `GET`/`PUT /api/v1/configuration/tunnel` exposes and updates only non-secret settings; the token is never returned. Quick Tunnel fallback is not permitted in Production.
- **Kaggle** remains batch/notebook only: no live inference endpoint and no tunnel, with or without a profile.
