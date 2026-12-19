# AutoMAUI Server — Optional Google Colab Inference Guide

AutoMAUI supports connecting its existing OpenAI-compatible HTTP inference adapter (`OpenAiCompatibleHttpInferenceProvider`) to an already-running personal Google Colab notebook serving a GGUF model via `llama.cpp` (`llama-server`).

Google Colab is an **optional, experimental** inference environment. AutoMAUI starts normally, executes deterministic Elsa workflows, and passes its full automated test suite without Google Colab, a GPU, or any remote inference endpoint.

## 1. Session Boundaries and Expectations

- **Temporary and session-bound:** Personal Google Colab runtimes are ephemeral and may disconnect after inactivity or maximum session duration. When the runtime ends, `llama-server`, its temporary HTTPS tunnel URL, and any files in `/content/` disappear.
- **No automatic revival:** AutoMAUI **cannot** wake, start, or recreate a terminated personal Colab runtime through any supported external API. When a session ends, AutoMAUI reports the provider as `Unavailable` with actionable diagnostics.
- **No keep-alive traffic:** AutoMAUI never sends periodic pings, heartbeats, or scheduled requests to keep a Colab session alive. Warm-up is strictly a one-time, best-effort startup preparation request.
- **No paid tier required:** The provided notebook runs on the free Colab tier and automatically falls back to CPU execution if no GPU is attached.
- **Ephemeral storage:** Models downloaded to `/content/models` are not durable across runtime resets.

## 2. Manual Google Colab Setup

1. Open [automaui_gguf_inference.ipynb](colab/automaui_gguf_inference.ipynb) in Google Colab (upload the file or open it from your fork).
2. *(Optional)* Select **Runtime -> Change runtime type** and choose a GPU if available, or stay on CPU.
3. Run cells 1–6 in order:
   - Cell 1 detects GPU vs CPU automatically.
   - Cell 2 configures the GGUF model source (`HF_REPO_ID` + `HF_FILENAME`, or `CUSTOM_MODEL_PATH`), context size, GPU layers, port, and optional temporary API key (entered via `getpass`, never hardcoded).
   - Cell 3 prepares `llama-server` (`llama.cpp`) and `cloudflared`.
   - Cell 4 downloads the selected GGUF model to ephemeral `/content/models/`.
   - Cell 5 starts `llama-server` and verifies local `/v1/models` readiness.
   - Cell 6 opens a temporary HTTPS quick tunnel (`https://<random>.trycloudflare.com`) and prints the effective URL.
4. Run cell 7 to confirm public HTTPS readiness before pointing `AutoMAUI.Server` at the URL.
5. Run cell 8 when finished to stop `cloudflared` and `llama-server` cleanly.

## 3. Server Configuration

Configure `AutoMAUI.Server` via environment variables or user secrets—never commit tunnel URLs or API keys to source control:

```powershell
$env:Inference__Provider = "OpenAiCompatibleHttp"
$env:Inference__Endpoint = "https://<temporary-session>.trycloudflare.com"
$env:Inference__ModelId  = "qwen2.5-1.5b-instruct-q4_k_m.gguf"
$env:Inference__ApiKey   = "<optional-session-api-key>"

# Optional timeout and readiness controls (defaults shown)
$env:Inference__ConnectionTimeoutSeconds = "10"
$env:Inference__HealthCheckTimeoutSeconds = "10"
$env:Inference__WarmUpTimeoutSeconds = "60"
$env:Inference__RequestTimeoutSeconds = "30"
$env:Inference__SupportsModelWarmUp = "true"
$env:Inference__RequireHttpsForRemoteEndpoints = "true"
```

### Security validation

- **HTTPS required for public tunnels:** When `RequireHttpsForRemoteEndpoints` is `true` (default), non-loopback endpoints (such as `*.trycloudflare.com`) must use `https://`. Local loopback endpoints (`http://localhost` / `http://127.0.0.1`) remain permitted for local `llama-server` development.
- **No URI credentials:** Embedded credentials (`https://user:pass@...`) are rejected at startup. Supply optional tokens only via `Inference:ApiKey`.
- **Safe logging:** API keys, prompts, and raw model responses are never logged.

## 4. Warm-Up and Lifecycle Behavior

AutoMAUI exposes two minimal endpoints on `InferenceController`:

- **`GET /api/inference/status`** — Returns the cached lifecycle state (`Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, or `Failed`) without contacting the remote endpoint or loading models.
- **`POST /api/inference/warmup?wait=false`** — Recommended for client startup. Initiates a single-flight, bounded, idempotent warm-up probe (`GET /v1/models`) and returns promptly with **HTTP 202 Accepted** (`Starting` or `LoadingModel`) without blocking application startup.
- **`POST /api/inference/warmup`** (or `?wait=true`) — Awaits completion of the single-flight warm-up probe and returns **HTTP 200 OK** with the resulting status snapshot.

### Readiness semantics

A successful TCP connection or HTTP 200 response alone is not treated as proof of readiness. The provider validates that `GET /v1/models` returns valid JSON containing a **non-empty `data` array**. If the server returns an empty model list (`{"data":[]}`), the provider reports `Unavailable` until a model is loaded.

### Concurrent and repeated requests

- Concurrent `POST /api/inference/warmup` calls share a single in-flight probe (no duplicate upstream requests).
- Once `Ready`, repeated warm-up calls return `Ready` immediately without issuing additional network requests.

## 5. Session Termination and Manual Recovery

When a Colab session disconnects or times out:

- Tunnel unavailability errors (`503`, `530`) or network failures (`HttpRequestException`) transition the provider to `Unavailable` with an actionable diagnostic message.
- The configured endpoint is preserved, and AutoMAUI makes **no attempt** to wake or recreate the Colab session.
- Deterministic Elsa workflow execution and all non-AI server features remain unaffected.

**To recover manually:**

1. Re-open the notebook in Google Colab and run cells 1–7 to obtain a new temporary HTTPS tunnel URL.
2. Update `Inference:Endpoint` (through reloadable configuration or restarting the server with the updated environment variable).
3. When `Inference:Endpoint` changes via `IOptionsMonitor<InferenceOptions>`, the provider automatically resets its stale `Unavailable` state to `Stopped`.
4. Call `POST /api/inference/warmup` (or `?wait=false`) to verify readiness against the new session.

## 6. Local Alternative

For durable local GGUF inference without temporary tunnels or session limits, use the embedded in-process `EmbeddedLlamaSharp` provider documented in [gguf-inference.md](gguf-inference.md).
