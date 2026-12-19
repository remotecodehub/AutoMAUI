# AutoMAUI Server — Local GGUF Inference Guide

AutoMAUI treats GGUF inference as an optional capability behind Application-owned ports (`IInferenceProvider` and `IInferenceService`). The server starts, runs deterministic Elsa workflows, and passes all standard automated tests without a GGUF model, GPU, or external inference server.

## 1. Architecture

- **Application (`AutoMAUI.Server.Application`):** Owns `IInferenceProvider`, `IInferenceService`, `InferenceOptions`, `EmbeddedGgufOptions`, and structured JSON output validation. Contains no LLamaSharp or HTTP client dependencies.
- **Infrastructure (`AutoMAUI.Server.Infrastructure`):** Implements:
  - `DisabledInferenceProvider` (default): reports `Unavailable` with zero I/O.
  - `EmbeddedLlamaSharpInferenceProvider`: loads and runs local GGUF models in-process via LLamaSharp (`StatelessExecutor`, GBNF JSON-object grammar constraint, bounded concurrency, and safe async disposal).
  - `OpenAiCompatibleHttpInferenceProvider`: connects to an external OpenAI-compatible `llama.cpp` server over HTTP (`IHttpClientFactory`).
- **Composition (`AutoMAUI.Server.Composition`):** Binds and validates `InferenceOptions` at startup and registers the selected provider.
- **Server (`AutoMAUI.Server`):** Exposes `GET /api/inference/status` (never loads models) and `POST /api/inference/warmup` (asynchronous, idempotent, single-flight).

## 2. NuGet Packages and Native Backends

`AutoMAUI.Server.Infrastructure` references:

- `LLamaSharp` `1.1.1`
- `LLamaSharp.Backend.Cpu` `1.1.1` (cross-platform baseline CPU backend)

### Optional GPU acceleration

For local GPU offload, install a matching GPU backend package whose version **exactly matches** the `LLamaSharp` package version (for example, `LLamaSharp.Backend.Cuda12` `1.1.1`) and set `Inference:Embedded:GpuLayerCount` to a positive value. Do not mix backend versions across different LLamaSharp releases.

## 3. Configuration

Configure inference through `appsettings.json` or environment variables (never commit model files, credentials, or machine-specific paths):

```json
{
  "Inference": {
    "Provider": "EmbeddedLlamaSharp",
    "RequestTimeoutSeconds": 30,
    "WarmUpTimeoutSeconds": 60,
    "MaxRequestCharacters": 16384,
    "MaxResponseBytes": 65536,
    "MaxConcurrentRequests": 2,
    "Embedded": {
      "ModelPath": "<path-to-local-model.gguf>",
      "ContextSize": 2048,
      "GpuLayerCount": 0,
      "MaxTokens": 512,
      "Temperature": 0.0,
      "TopP": 0.95,
      "Seed": 42,
      "UseJsonGrammar": true
    }
  }
}
```

Equivalent PowerShell environment variables:

```powershell
$env:Inference__Provider = "EmbeddedLlamaSharp"
$env:Inference__Embedded__ModelPath = "<path-to-local-model.gguf>"
$env:Inference__Embedded__ContextSize = "2048"
$env:Inference__Embedded__GpuLayerCount = "0"
```

When `Inference:Provider` is `Disabled` (the default), no model path or endpoint is required. If `EmbeddedLlamaSharp` is selected and the model file does not exist, `GET /api/inference/status` remains `Stopped` and `POST /api/inference/warmup` reports `Unavailable` without crashing the server.

## 4. Running Opt-In Real GGUF Integration Tests

Real-model tests in `EmbeddedGgufOptInTests` are skipped by default in local runs and GitHub Actions CI. They execute only when all prerequisites are present:

```powershell
$env:AUTOMAI_GGUF_TESTS_ENABLED = "true"
$env:AUTOMAI_GGUF_MODEL_PATH = "<path-to-local-model.gguf>"
$env:AUTOMAI_GGUF_CONTEXT_SIZE = "2048"      # optional
$env:AUTOMAI_GGUF_GPU_LAYER_COUNT = "0"      # optional (0 = CPU)

dotnet test tests/server/AutoMAUI.Server.Tests/AutoMAUI.Server.Tests.csproj `
  --filter "FullyQualifiedName~EmbeddedGgufOptInTests" `
  --verbosity normal
```

To test against an external OpenAI-compatible `llama.cpp` server instead, set `Inference:Provider = "OpenAiCompatibleHttp"`, `Inference:Endpoint`, and `Inference:ModelId`.

## 5. Troubleshooting

- **Missing native backend (`Unavailable`):** Verify `LLamaSharp.Backend.Cpu` (or a matching GPU backend) has the exact same version as `LLamaSharp` and that the runtime architecture (for example `win-x64` or `linux-x64`) is supported.
- **Slow CPU generation:** Use a small quantized GGUF model (such as Q4_K_M 1B–3B), reduce `ContextSize` and `MaxTokens`, or offload layers with a matching GPU backend.
- **Warm-up timeout:** Increase `Inference:WarmUpTimeoutSeconds` for larger models on slower disks.
