# AutoMAUI Server — Local GGUF Inference Guide

AutoMAUI treats GGUF inference as an optional capability behind Application-owned ports (`IInferenceProvider` and `IInferenceService`). The server starts, runs deterministic Elsa workflows, and passes all standard automated tests without a GGUF model, GPU, or external inference server.

## 1. Architecture

- **Application (`AutoMAUI.Server.Application`):** Owns `IInferenceProvider`, `IInferenceService`, `InferenceOptions`, `EmbeddedGgufOptions`, and structured JSON output validation. Contains no LLamaSharp or HTTP client dependencies.
- **Infrastructure (`AutoMAUI.Server.Infrastructure`):** Implements:
  - `DisabledInferenceProvider` (default): reports `Unavailable` with zero I/O.
  - `EmbeddedLlamaSharpInferenceProvider`: loads and runs local GGUF models in-process via LLamaSharp (`StatelessExecutor`, GBNF JSON-object grammar constraint, explicit `Cpu`/`Cuda12`/`Vulkan` backend selection, single-GPU isolation via `GPUSplitMode.None`, bounded concurrency, and safe async disposal).
  - `OpenAiCompatibleHttpInferenceProvider`: connects to an external OpenAI-compatible `llama.cpp` server over HTTP (`IHttpClientFactory`).
- **Composition (`AutoMAUI.Server.Composition`):** Binds and validates `InferenceOptions` at startup and registers the selected provider.
- **Server (`AutoMAUI.Server`):** Exposes `GET /api/inference/status` (never loads models) and `POST /api/inference/warmup` (asynchronous, idempotent, single-flight).

## 2. NuGet Packages and Native Backends

`AutoMAUI.Server.Infrastructure` uses a matching `0.27.0` LLamaSharp package baseline:

- `LLamaSharp` `0.27.0` (default)
- `LLamaSharp.Backend.Cpu` `0.27.0` (default cross-platform CPU fallback)
- `LLamaSharp.Backend.Cuda12` `0.27.0` (opt-in via `-p:EnableLlamaSharpCuda12=true`)
- `LLamaSharp.Backend.Vulkan` `0.27.0` (opt-in via `-p:EnableLlamaSharpVulkan=true`)

All backend packages **must exactly match** the `LLamaSharp` core package version. Standard builds and GitHub Actions CI restore only `LLamaSharp` and `LLamaSharp.Backend.Cpu` so CI never requires GPU drivers, CUDA, or Vulkan.

> **Version note:** `LLamaSharp` `0.30.0` was evaluated and rejected because its P/Invoke `LLamaModelParams` marshaling caused `llama.cpp` to receive `vocab_only = 1` (skipping weight tensors and aborting context creation with `GGML_ASSERT(n_backends > 0)`). `LLamaSharp` `1.1.1` has no matching `LLamaSharp.Backend.Vulkan` package. `0.27.0` provides a complete, working matched set across CPU, CUDA 12, and Vulkan.

### Backend requirements and fallback behavior

- **`Cpu`:** Always available via `LLamaSharp.Backend.Cpu` (`NativeLibraryWithAvx` on x64 hosts).
- **`Cuda12`:** Requires `-p:EnableLlamaSharpCuda12=true` and official NVIDIA CUDA 12 runtime libraries (`cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll`) on the process `PATH`. `Cuda12NativeLibrarySelectingPolicy` explicitly targets `cuda12` so CUDA 12 works cleanly even when CUDA Toolkit 13.x (such as 13.5) is installed side-by-side on the same machine.
- **`Vulkan`:** Requires `-p:EnableLlamaSharpVulkan=true` and a Vulkan-capable GPU driver (supports both AMD and NVIDIA GPUs).
- **No silent fallback:** When `AllowCpuFallback` is `false` (default) and a GPU backend cannot be resolved, warm-up reports `Unavailable` with a clear diagnostic rather than silently running on CPU. When `AllowCpuFallback` is `true`, fallback to CPU is explicitly reported in the status message and logs.
- **Single-GPU isolation:** The provider sets `SplitMode = GPUSplitMode.None`, ensuring only the GPU identified by `MainGpu` receives offloaded layers rather than splitting tensors across unrelated GPUs.
- **Process isolation:** LLamaSharp loads one native backend per OS process. Switching between `Cpu`, `Cuda12`, and `Vulkan` requires restarting the process (or running separate test invocations).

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
      "Backend": "Cpu",
      "AllowCpuFallback": false,
      "ModelPath": "<path-to-local-model.gguf>",
      "ContextSize": 4096,
      "GpuLayerCount": 0,
      "Threads": 6,
      "MainGpu": 0,
      "MaxTokens": 512,
      "Temperature": 0.0,
      "TopP": 0.95,
      "Seed": 42,
      "UseJsonGrammar": true
    }
  }
}
```

Recommended local model location on Windows (outside the repository):

```powershell
$modelPath = Join-Path $env:LOCALAPPDATA "AutoMAUI\Models\qwen2.5-1.5b-instruct-q4_k_m.gguf"
```

When `Inference:Provider` is `Disabled` (the default), no model path or endpoint is required. If `EmbeddedLlamaSharp` is selected and the model file does not exist, `GET /api/inference/status` remains `Stopped` and `POST /api/inference/warmup` reports `Unavailable` without crashing the server.

## 4. Running Opt-In Real GGUF Integration Tests

Real-model tests in `EmbeddedGgufOptInTests` are skipped by default in local runs and GitHub Actions CI. Because LLamaSharp locks its native backend per process, run each backend in its own `dotnet test` invocation.

### CPU baseline

```powershell
$env:AUTOMAI_GGUF_TESTS_ENABLED = "true"
$env:AUTOMAI_GGUF_BACKEND = "Cpu"
$env:AUTOMAI_GGUF_MODEL_PATH = Join-Path $env:LOCALAPPDATA "AutoMAUI\Models\qwen2.5-1.5b-instruct-q4_k_m.gguf"
$env:AUTOMAI_GGUF_CONTEXT_SIZE = "4096"
$env:AUTOMAI_GGUF_GPU_LAYER_COUNT = "0"
$env:AUTOMAI_GGUF_THREADS = "6"

dotnet test tests/server/AutoMAUI.Server.Tests/AutoMAUI.Server.Tests.csproj `
  --filter "Category=RealGguf-Cpu" `
  --logger "console;verbosity=detailed"
```

### NVIDIA CUDA 12

Requires official NVIDIA CUDA 12 runtime DLLs (`cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll`) on the process `PATH`. On machines that already have CUDA Toolkit 13.x installed, keep CUDA 13.x intact and place the official NVIDIA CUDA 12.x redistributable runtime DLLs (from NVIDIA's CUDA Toolkit 12.x or `developer.download.nvidia.com/compute/cuda/redist/`) in a separate user-local directory such as `%LOCALAPPDATA%\AutoMAUI\Cuda12Runtime\bin`, then prepend it to the process `PATH` without modifying machine-wide `PATH`:

```powershell
$cuda12Bin = Join-Path $env:LOCALAPPDATA "AutoMAUI\Cuda12Runtime\bin"
$env:PATH = "$cuda12Bin;$env:PATH"

$env:AUTOMAI_GGUF_TESTS_ENABLED = "true"
$env:AUTOMAI_GGUF_BACKEND = "Cuda12"
$env:AUTOMAI_GGUF_MODEL_PATH = Join-Path $env:LOCALAPPDATA "AutoMAUI\Models\qwen2.5-1.5b-instruct-q4_k_m.gguf"
$env:AUTOMAI_GGUF_CONTEXT_SIZE = "4096"
$env:AUTOMAI_GGUF_GPU_LAYER_COUNT = "20" # or 99 for full offload (29/29 on Qwen2.5-1.5B)
$env:AUTOMAI_GGUF_MAIN_GPU = "0"

dotnet test tests/server/AutoMAUI.Server.Tests/AutoMAUI.Server.Tests.csproj `
  -p:EnableLlamaSharpCuda12=true `
  --filter "Category=RealGguf-Cuda12" `
  --logger "console;verbosity=detailed"
```

### Vulkan (AMD or NVIDIA)

Use `vulkaninfo --summary` to confirm the Vulkan device index (`MainGpu`). For example, on a dual-GPU system where `GPU0` is NVIDIA and `GPU1` is AMD:

```powershell
$env:AUTOMAI_GGUF_TESTS_ENABLED = "true"
$env:AUTOMAI_GGUF_BACKEND = "Vulkan"
$env:AUTOMAI_GGUF_MODEL_PATH = Join-Path $env:LOCALAPPDATA "AutoMAUI\Models\qwen2.5-1.5b-instruct-q4_k_m.gguf"
$env:AUTOMAI_GGUF_CONTEXT_SIZE = "4096"
$env:AUTOMAI_GGUF_GPU_LAYER_COUNT = "29"
$env:AUTOMAI_GGUF_MAIN_GPU = "1"   # 0 for Vulkan0, 1 for Vulkan1

dotnet test tests/server/AutoMAUI.Server.Tests/AutoMAUI.Server.Tests.csproj `
  -p:EnableLlamaSharpVulkan=true `
  --filter "Category=RealGguf-Vulkan" `
  --logger "console;verbosity=detailed"
```

To test against an external OpenAI-compatible `llama.cpp` server (or an optional Google Colab session—see [colab-inference.md](colab-inference.md)) instead, set `Inference:Provider = "OpenAiCompatibleHttp"`, `Inference:Endpoint`, and `Inference:ModelId`.

## 5. GPU Diagnostics and Troubleshooting

- **NVIDIA GPU verification:** Run `nvidia-smi --query-gpu=index,name,driver_version,memory.total,memory.used,memory.free --format=csv`.
- **Vulkan GPU enumeration:** Run `vulkaninfo --summary` to inspect device indices (`GPU0`, `GPU1`, ...) and Vulkan API versions.
- **CUDA 12 missing runtime DLLs:** `LLamaSharp.Backend.Cuda12` `0.27.0` links `cudart64_12.dll` and `cublas64_12.dll`. CUDA 13.x does not supply CUDA 12 runtime DLLs; install a CUDA 12.x toolkit/redistributable side-by-side and prepend its `bin` folder to the process `PATH`, or use the `Vulkan` backend (`MainGpu=0`) as an alternative.
- **Stale native binaries after switching backends:** Delete `bin/Debug/net11.0/runtimes/` before rebuilding with a different `-p:EnableLlamaSharp*` property.
- **Verbose native logs:** Set `AUTOMAI_GGUF_VERBOSE=true` to stream raw `llama.cpp` diagnostics to standard error during local troubleshooting.
