#!/usr/bin/env bash
set -Eeuo pipefail

# ==============================================================================
# AutoMAUI Portable Container Entrypoint (Stage 09.01)
# Supports AUTOMAI_CONTAINER_ROLE=api|inference
# Never prints or passes secrets in command-line arguments.
# ==============================================================================

ROLE="${AUTOMAI_CONTAINER_ROLE:-api}"
HOST="${AUTOMAI_SERVER_HOST:-0.0.0.0}"
PORT="${AUTOMAI_SERVER_PORT:-8080}"
STARTUP_TIMEOUT="${AUTOMAI_STARTUP_TIMEOUT:-300}"

LLAMA_PID=""
TUNNEL_PID=""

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

run_api_role() {
    echo "[AutoMAUI] Starting AutoMAUI.Server in API role on http://${HOST}:${PORT} (GPU not required)..."
    export ASPNETCORE_URLS="http://${HOST}:${PORT}"
    exec dotnet /app/server/AutoMAUI.Server.dll
}

validate_gpu_for_inference() {
    if command -v nvidia-smi >/dev/null 2>&1 && nvidia-smi >/dev/null 2>&1; then
        echo "[AutoMAUI] NVIDIA GPU detected:"
        nvidia-smi --query-gpu=name,memory.total,driver_version --format=csv,noheader || true
        return 0
    fi

    if [[ "${AUTOMAI_ALLOW_CPU_FALLBACK:-false}" == "true" ]]; then
        echo "[AutoMAUI][WARN] No NVIDIA GPU detected; explicit CPU fallback enabled (AUTOMAI_ALLOW_CPU_FALLBACK=true)."
        export AUTOMAI_GPU_LAYERS=0
        return 0
    fi

    echo "[AutoMAUI][ERROR] No NVIDIA GPU detected and AUTOMAI_ALLOW_CPU_FALLBACK is not true. Aborting inference startup." >&2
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

run_inference_role() {
    echo "[AutoMAUI] Starting AutoMAUI in INFERENCE role..."
    validate_gpu_for_inference

    local model_file
    model_file="$(/app/scripts/download-model.sh)"

    local ctx_size="${AUTOMAI_CONTEXT_SIZE:-4096}"
    local gpu_layers="${AUTOMAI_GPU_LAYERS:--1}"
    local parallel="${AUTOMAI_PARALLEL_SLOTS:-2}"
    local batch_size="${AUTOMAI_BATCH_SIZE:-512}"

    # Pass bearer API key via LLAMA_API_KEY env var rather than CLI args so secrets never appear in ps.
    if [[ -n "${AUTOMAI_INFERENCE_API_KEY:-}" ]]; then
        export LLAMA_API_KEY="$AUTOMAI_INFERENCE_API_KEY"
    fi

    echo "[AutoMAUI] Launching llama-server on ${HOST}:${PORT} (ctx=${ctx_size}, ngl=${gpu_layers}, parallel=${parallel})..."
    llama-server \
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

        if /app/scripts/healthcheck.sh >/dev/null 2>&1; then
            echo "[AutoMAUI] llama-server is ready."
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
