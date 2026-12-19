#!/usr/bin/env bash
set -Eeuo pipefail

# ==============================================================================
# AutoMAUI Portable Container Entrypoint (Stage 09.01 / Prebuilt Backends)
# Supports:
#   - AUTOMAI_CONTAINER_ROLE=api|inference
#   - AUTOMAI_INFERENCE_BACKEND=cuda|vulkan (or --backend cuda|vulkan; defaults to cuda)
# Never prints or passes secrets in command-line arguments.
# ==============================================================================

ROLE="${AUTOMAI_CONTAINER_ROLE:-api}"
BACKEND_RAW="${AUTOMAI_INFERENCE_BACKEND:-}"
HOST="${AUTOMAI_SERVER_HOST:-0.0.0.0}"
PORT="${AUTOMAI_SERVER_PORT:-8080}"
STARTUP_TIMEOUT="${AUTOMAI_STARTUP_TIMEOUT:-300}"
VALIDATE_CONFIG_ONLY="false"

# Parse optional Docker runtime arguments (for example: --backend vulkan or --validate-config)
while [[ $# -gt 0 ]]; do
    case "$1" in
        --backend)
            if [[ $# -lt 2 ]]; then
                echo "[AutoMAUI][ERROR] Missing value after --backend. Expected 'cuda' or 'vulkan'." >&2
                exit 1
            fi
            BACKEND_RAW="$2"
            shift 2
            ;;
        --backend=*)
            BACKEND_RAW="${1#*=}"
            shift
            ;;
        --validate-config)
            VALIDATE_CONFIG_ONLY="true"
            shift
            ;;
        *)
            echo "[AutoMAUI][ERROR] Unsupported runtime argument '$1'." >&2
            exit 1
            ;;
    esac
done

LLAMA_PID=""
TUNNEL_PID=""
LLAMA_BIN=""
LLAMA_LIB_DIR=""
BACKEND=""

cleanup() {
    echo "[AutoMAUI] Shutting down container processes..."
    if [[ -n "$TUNNEL_PID" ]] && kill -0 "$TUNNEL_PID" 2>/dev/null; then
        kill -TERM "$TUNNEL_PID" 2>/dev/null || true
    fi
    if [[ -n "$LLAMA_PID" ]] && kill -0 "$LLAMA_PID" 2>/dev/null; then
        kill -TERM "$LLAMA_PID" 2>/dev/null || true
    fi
    wait || true
}

trap cleanup SIGTERM SIGINT

resolve_inference_backend() {
    local normalized
    normalized="$(printf '%s' "${BACKEND_RAW}" | tr '[:upper:]' '[:lower:]' | xargs)"

    # Default to cuda when backend argument / environment variable is absent or empty.
    if [[ -z "$normalized" ]]; then
        normalized="cuda"
    fi

    case "$normalized" in
        cuda)
            BACKEND="cuda"
            LLAMA_LIB_DIR="/app/llama/cuda"
            LLAMA_BIN="${LLAMA_LIB_DIR}/llama-server"
            ;;
        vulkan)
            BACKEND="vulkan"
            LLAMA_LIB_DIR="/app/llama/vulkan"
            LLAMA_BIN="${LLAMA_LIB_DIR}/llama-server"
            ;;
        *)
            echo "[AutoMAUI][ERROR] Unsupported AUTOMAI_INFERENCE_BACKEND='${BACKEND_RAW}'. Expected 'cuda' or 'vulkan'." >&2
            exit 1
            ;;
    esac

    if [[ ! -x "$LLAMA_BIN" ]]; then
        echo "[AutoMAUI][ERROR] Selected llama-server binary for backend '${BACKEND}' is missing or not executable at '${LLAMA_BIN}'." >&2
        exit 1
    fi

    export LD_LIBRARY_PATH="${LLAMA_LIB_DIR}:${LD_LIBRARY_PATH:-}"
    echo "[AutoMAUI] Selected inference backend: ${BACKEND} (${LLAMA_BIN})"
}

run_api_role() {
    echo "[AutoMAUI] Starting AutoMAUI.Server in API role on http://${HOST}:${PORT} (GPU not required)..."
    export ASPNETCORE_URLS="http://${HOST}:${PORT}"
    exec dotnet /app/server/AutoMAUI.Server.dll
}

validate_gpu_for_inference() {
    if [[ "$BACKEND" == "cuda" ]]; then
        if command -v nvidia-smi >/dev/null 2>&1 && nvidia-smi >/dev/null 2>&1; then
            echo "[AutoMAUI] NVIDIA GPU detected for CUDA backend:"
            nvidia-smi --query-gpu=name,memory.total,driver_version --format=csv,noheader || true
            return 0
        fi
    elif [[ "$BACKEND" == "vulkan" ]]; then
        if [[ -d /dev/dri ]] && ls /dev/dri/renderD* >/dev/null 2>&1; then
            echo "[AutoMAUI] DRM render device detected for Vulkan backend."
            return 0
        fi
        if command -v nvidia-smi >/dev/null 2>&1 && nvidia-smi >/dev/null 2>&1; then
            echo "[AutoMAUI] NVIDIA GPU detected for Vulkan backend."
            return 0
        fi
    fi

    if [[ "${AUTOMAI_ALLOW_CPU_FALLBACK:-false}" == "true" ]]; then
        echo "[AutoMAUI][WARN] No compatible GPU detected for backend '${BACKEND}'; explicit CPU fallback enabled (AUTOMAI_ALLOW_CPU_FALLBACK=true)."
        export AUTOMAI_GPU_LAYERS=0
        return 0
    fi

    echo "[AutoMAUI][ERROR] No compatible GPU detected for backend '${BACKEND}' and AUTOMAI_ALLOW_CPU_FALLBACK is not true. Aborting inference startup." >&2
    exit 1
}

start_cloudflare_tunnel() {
    local mode="${AUTOMAI_TUNNEL_MODE:-none}"
    local target_url="http://127.0.0.1:${PORT}"

    if [[ "$mode" == "none" ]]; then
        echo "[AutoMAUI] Cloudflare Tunnel disabled (AUTOMAI_TUNNEL_MODE=none); direct endpoint active on ${HOST}:${PORT}."
        return 0
    fi

    if [[ "$mode" == "named" || -n "${CLOUDFLARE_TUNNEL_TOKEN:-}" ]]; then
        if [[ -z "${CLOUDFLARE_TUNNEL_TOKEN:-}" ]]; then
            echo "[AutoMAUI][ERROR] CLOUDFLARE_TUNNEL_TOKEN is required for named tunnel mode." >&2
            exit 1
        fi
        echo "[AutoMAUI] Starting Cloudflare Named Tunnel (${CLOUDFLARE_TUNNEL_NAME:-configured})..."
        # Pass token via TUNNEL_TOKEN env var so it never appears in CLI args.
        export TUNNEL_TOKEN="$CLOUDFLARE_TUNNEL_TOKEN"
        cloudflared tunnel --no-autoupdate run &
        TUNNEL_PID=$!
        if [[ -n "${CLOUDFLARE_TUNNEL_HOSTNAME:-}" ]]; then
            echo "[AutoMAUI] Named Tunnel configured for hostname: https://${CLOUDFLARE_TUNNEL_HOSTNAME#https://}"
        fi
        return 0
    fi

    if [[ "$mode" == "quick" ]]; then
        local tunnel_log="/tmp/cloudflared-quick.log"
        rm -f "$tunnel_log"
        echo "[AutoMAUI] Starting ephemeral Cloudflare Quick Tunnel targeting ${target_url}..."
        cloudflared tunnel --no-autoupdate --url "$target_url" >"$tunnel_log" 2>&1 &
        TUNNEL_PID=$!

        for _ in $(seq 1 30); do
            if ! kill -0 "$TUNNEL_PID" 2>/dev/null; then
                echo "[AutoMAUI][ERROR] cloudflared Quick Tunnel exited unexpectedly." >&2
                exit 1
            fi
            local url
            url="$(grep -Eo 'https://[a-zA-Z0-9-]+\.trycloudflare\.com' "$tunnel_log" | head -n 1 || true)"
            if [[ -n "$url" ]]; then
                echo "[AutoMAUI] Ephemeral Cloudflare Quick Tunnel active: $url"
                return 0
            fi
            sleep 1
        done

        echo "[AutoMAUI][ERROR] Timed out waiting for Cloudflare Quick Tunnel URL." >&2
        exit 1
    fi

    echo "[AutoMAUI][ERROR] Unknown AUTOMAI_TUNNEL_MODE: $mode" >&2
    exit 1
}

resolve_bootstrap_model_file() {
    local models_dir="${AUTOMAI_MODELS_DIR:-/models}"
    local target_path=""

    if [[ -n "${AUTOMAI_MODEL_PATH:-}" ]]; then
        target_path="${AUTOMAI_MODEL_PATH}"
    elif [[ -n "${HF_FILENAME:-}" ]]; then
        target_path="${models_dir}/${HF_FILENAME}"
    fi

    # If a local GGUF model is already provisioned on the mounted volume, use it directly.
    if [[ -n "$target_path" && -f "$target_path" ]]; then
        local file_size
        file_size="$(stat -c%s "$target_path" 2>/dev/null || wc -c < "$target_path")"
        if [[ "$file_size" -gt 1048576 ]]; then
            echo "[AutoMAUI] Using provisioned local GGUF model at $target_path ($file_size bytes)." >&2
            printf '%s\n' "$target_path"
            return 0
        fi
    fi

    # Delegate model download to the AutoMAUI Server Model Management API when AUTOMAI_API_URL is configured.
    if [[ -n "${AUTOMAI_API_URL:-}" ]]; then
        local api_base="${AUTOMAI_API_URL%/}"
        echo "[AutoMAUI] Requesting model preparation via AutoMAUI Server API (${api_base}/api/v1/models/download)..." >&2
        local response
        response="$(curl -fsS --max-time 1800 -X POST -H "Content-Type: application/json" -d '{"wait":true}' "${api_base}/api/v1/models/download")"
        local resolved
        resolved="$(printf '%s' "$response" | jq -er '.resolvedFilePath // empty')"
        if [[ -n "$resolved" && -f "$resolved" ]]; then
            printf '%s\n' "$resolved"
            return 0
        fi
    fi

    echo "[AutoMAUI][ERROR] Local GGUF model not found at '${target_path:-<unset>}'. Provision the model via the AutoMAUI Server Model Management API (/api/v1/models/download) or mount a pre-downloaded GGUF file." >&2
    exit 1
}

probe_llama_readiness() {
    if [[ -n "${AUTOMAI_INFERENCE_API_KEY:-}" ]]; then
        printf 'header = "Authorization: Bearer %s"\n' "$AUTOMAI_INFERENCE_API_KEY" | \
            curl -fsS --max-time 5 --config - "http://127.0.0.1:${PORT}/v1/models" >/dev/null
    else
        curl -fsS --max-time 5 "http://127.0.0.1:${PORT}/v1/models" >/dev/null
    fi
}

run_inference_role() {
    echo "[AutoMAUI] Starting AutoMAUI in INFERENCE role..."
    resolve_inference_backend

    if [[ "$VALIDATE_CONFIG_ONLY" == "true" ]]; then
        echo "[AutoMAUI] Configuration validation passed (role=${ROLE}, backend=${BACKEND})."
        exit 0
    fi

    validate_gpu_for_inference

    local model_file
    model_file="$(resolve_bootstrap_model_file)"

    local ctx_size="${AUTOMAI_CONTEXT_SIZE:-4096}"
    local gpu_layers="${AUTOMAI_GPU_LAYERS:--1}"
    local parallel="${AUTOMAI_PARALLEL_SLOTS:-2}"
    local batch_size="${AUTOMAI_BATCH_SIZE:-512}"

    # Pass bearer API key via LLAMA_API_KEY env var rather than CLI args so secrets never appear in ps.
    if [[ -n "${AUTOMAI_INFERENCE_API_KEY:-}" ]]; then
        export LLAMA_API_KEY="$AUTOMAI_INFERENCE_API_KEY"
    fi

    echo "[AutoMAUI] Launching llama-server (${BACKEND}) on ${HOST}:${PORT} (ctx=${ctx_size}, ngl=${gpu_layers}, parallel=${parallel})..."
    "$LLAMA_BIN" \
        --model "$model_file" \
        --host "$HOST" \
        --port "$PORT" \
        --ctx-size "$ctx_size" \
        --n-gpu-layers "$gpu_layers" \
        --parallel "$parallel" \
        --batch-size "$batch_size" &
    LLAMA_PID=$!

    # Wait for local llama-server /v1/models readiness within AUTOMAI_STARTUP_TIMEOUT.
    local elapsed=0
    while [[ "$elapsed" -lt "$STARTUP_TIMEOUT" ]]; do
        if ! kill -0 "$LLAMA_PID" 2>/dev/null; then
            echo "[AutoMAUI][ERROR] llama-server exited prematurely during startup." >&2
            exit 1
        fi

        if probe_llama_readiness >/dev/null 2>&1; then
            echo "[AutoMAUI] llama-server (${BACKEND}) is ready."
            break
        fi

        sleep 2
        elapsed=$((elapsed + 2))
    done

    if [[ "$elapsed" -ge "$STARTUP_TIMEOUT" ]]; then
        echo "[AutoMAUI][ERROR] llama-server did not become ready within ${STARTUP_TIMEOUT}s." >&2
        exit 1
    fi

    start_cloudflare_tunnel
    wait "$LLAMA_PID"
}

case "$ROLE" in
    api)
        if [[ "$VALIDATE_CONFIG_ONLY" == "true" ]]; then
            echo "[AutoMAUI] Configuration validation passed (role=${ROLE})."
            exit 0
        fi
        run_api_role
        ;;
    inference)
        run_inference_role
        ;;
    *)
        echo "[AutoMAUI][ERROR] Invalid AUTOMAI_CONTAINER_ROLE='$ROLE'. Expected 'api' or 'inference'." >&2
        exit 1
        ;;
esac
