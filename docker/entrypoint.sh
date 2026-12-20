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

# Maps a flat environment variable (SOURCE) to its hierarchical .NET configuration key (TARGET)
# whenever SOURCE is non-empty. Never prints or logs secret values.
map_env() {
    local target="$1"
    local source="$2"
    local value="${!source-}"
    if [[ -n "$value" ]]; then
        export "${target}=${value}"
    fi
}

# Extra environment assignments whose keys contain dots (valid in POSIX env / .NET config, but not bash identifiers).
EXTRA_DOTNET_ENV=()

# Resolves all flat runtime environment variables into .NET hierarchical (__) configuration keys
# before starting AutoMAUI.Server. Explicit hierarchical variables (e.g. Inference__Provider) are
# preserved whenever their flat alias is not set.
resolve_api_environment() {
    # Host, URLs & Logging
    map_env AllowedHosts ALLOWED_HOSTS
    map_env Logging__LogLevel__Default AUTOMAI_LOG_LEVEL
    map_env Logging__LogLevel__Default LOGGING_LEVEL_DEFAULT
    if [[ -n "${LOGGING_LEVEL_ASPNETCORE:-}" ]]; then
        EXTRA_DOTNET_ENV+=("Logging__LogLevel__Microsoft.AspNetCore=${LOGGING_LEVEL_ASPNETCORE}")
    fi
    if [[ -n "${LOGGING_LEVEL_LIFETIME:-}" ]]; then
        EXTRA_DOTNET_ENV+=("Logging__LogLevel__Microsoft.Hosting.Lifetime=${LOGGING_LEVEL_LIFETIME}")
    fi

    # ServerOptions
    map_env Server__ServiceName SERVER_SERVICE_NAME
    map_env Server__ShutdownTimeoutSeconds SERVER_SHUTDOWN_TIMEOUT_SECONDS
    map_env Server__EnableHttpsRedirection SERVER_ENABLE_HTTPS_REDIRECTION

    # DatabaseOptions
    map_env Database__ConnectionString DATABASE_CONNECTION_STRING
    map_env Database__AutoMigrateOnStartup DATABASE_AUTO_MIGRATE_ON_STARTUP

    # SecretProtectionOptions (durable key directory + master key; never printed)
    map_env SecretProtection__KeyDirectory AUTOMAI_SECRET_KEY_DIR
    map_env SecretProtection__MasterKey AUTOMAI_SECRET_MASTER_KEY
    map_env SecretProtection__RequireHttpsForRemoteApi AUTOMAI_SECRET_REQUIRE_HTTPS
    map_env SecretProtection__AutoImportLegacyEnvSecretsOnStartup AUTOMAI_SECRET_AUTO_IMPORT_ENV

    # JwtOptions
    map_env Jwt__SigningKey JWT_KEY
    map_env Jwt__Issuer JWT_ISSUER
    map_env Jwt__Audience JWT_AUDIENCE
    map_env Jwt__AccessTokenExpirationMinutes JWT_EXPIRATION_MINUTES
    map_env Jwt__ClockSkewSeconds JWT_CLOCK_SKEW_SECONDS

    # BootstrapAdminOptions
    map_env BootstrapAdmin__SeedUserEmail SEED_USER_EMAIL
    map_env BootstrapAdmin__RequireEmailDeliveryOnBootstrap BOOTSTRAP_REQUIRE_EMAIL_DELIVERY

    # SmtpOptions
    map_env Smtp__Host SMTP_HOST
    map_env Smtp__Port SMTP_PORT
    map_env Smtp__User SMTP_USER
    map_env Smtp__Password SMTP_PASS
    map_env Smtp__FromEmail SMTP_FROM_EMAIL
    map_env Smtp__FromName SMTP_FROM_NAME
    map_env Smtp__UseStartTls SMTP_USE_STARTTLS
    map_env Smtp__TimeoutMilliseconds SMTP_TIMEOUT_MS

    # InferenceOptions & EmbeddedGgufOptions
    map_env Inference__Enabled INFERENCE_ENABLED
    map_env Inference__Provider INFERENCE_PROVIDER
    map_env Inference__Endpoint INFERENCE_ENDPOINT
    map_env Inference__ModelId INFERENCE_MODEL_ID
    map_env Inference__ApiKey INFERENCE_API_KEY
    map_env Inference__RequestTimeoutSeconds INFERENCE_REQUEST_TIMEOUT_SECONDS
    map_env Inference__ConnectionTimeoutSeconds INFERENCE_CONNECTION_TIMEOUT_SECONDS
    map_env Inference__HealthCheckTimeoutSeconds INFERENCE_HEALTH_CHECK_TIMEOUT_SECONDS
    map_env Inference__WarmUpTimeoutSeconds INFERENCE_WARMUP_TIMEOUT_SECONDS
    map_env Inference__RequireHttpsForRemoteEndpoints INFERENCE_REQUIRE_HTTPS_FOR_REMOTE_ENDPOINTS
    map_env Inference__MaxRequestCharacters INFERENCE_MAX_REQUEST_CHARACTERS
    map_env Inference__MaxResponseBytes INFERENCE_MAX_RESPONSE_BYTES
    map_env Inference__MaxConcurrentRequests INFERENCE_MAX_CONCURRENT_REQUESTS
    map_env Inference__SupportsModelWarmUp INFERENCE_SUPPORTS_MODEL_WARMUP
    map_env Inference__Embedded__ModelPath INFERENCE_EMBEDDED_MODEL_PATH
    map_env Inference__Embedded__Backend INFERENCE_EMBEDDED_BACKEND
    map_env Inference__Embedded__AllowCpuFallback INFERENCE_EMBEDDED_ALLOW_CPU_FALLBACK
    map_env Inference__Embedded__ContextSize INFERENCE_EMBEDDED_CONTEXT_SIZE
    map_env Inference__Embedded__GpuLayerCount INFERENCE_EMBEDDED_GPU_LAYER_COUNT
    map_env Inference__Embedded__Threads INFERENCE_EMBEDDED_THREADS
    map_env Inference__Embedded__MainGpu INFERENCE_EMBEDDED_MAIN_GPU
    map_env Inference__Embedded__MaxTokens INFERENCE_EMBEDDED_MAX_TOKENS
    map_env Inference__Embedded__Temperature INFERENCE_EMBEDDED_TEMPERATURE
    map_env Inference__Embedded__TopP INFERENCE_EMBEDDED_TOP_P
    map_env Inference__Embedded__Seed INFERENCE_EMBEDDED_SEED
    map_env Inference__Embedded__UseJsonGrammar INFERENCE_EMBEDDED_USE_JSON_GRAMMAR

    # ModelStorageOptions
    map_env ModelStorage__ModelsDirectory AUTOMAI_MODELS_DIR
    map_env ModelStorage__ModelPath AUTOMAI_MODEL_PATH
    map_env ModelStorage__RepositoryId HF_REPO_ID
    map_env ModelStorage__Filename HF_FILENAME
    map_env ModelStorage__Revision HF_REVISION
    map_env ModelStorage__HuggingFaceBaseUrl HUGGINGFACE_BASE_URL
    map_env ModelStorage__MinimumValidFileSizeBytes MODEL_MIN_VALID_FILE_SIZE_BYTES
    map_env ModelStorage__DownloadTimeoutSeconds MODEL_DOWNLOAD_TIMEOUT_SECONDS

    # ProvisioningOptions — General
    map_env Provisioning__DefaultDockerImage PROVISIONING_DEFAULT_DOCKER_IMAGE
    map_env Provisioning__DefaultModelRepoId HF_REPO_ID
    map_env Provisioning__DefaultModelFilename HF_FILENAME
    map_env Provisioning__DefaultModelRevision HF_REVISION
    map_env Provisioning__HuggingFaceToken HF_TOKEN
    map_env Provisioning__InferenceApiKey AUTOMAI_INFERENCE_API_KEY
    map_env Provisioning__DefaultContextSize AUTOMAI_CONTEXT_SIZE
    map_env Provisioning__DefaultGpuLayers AUTOMAI_GPU_LAYERS
    map_env Provisioning__ProviderApiTimeoutSeconds PROVISIONING_API_TIMEOUT_SECONDS
    map_env Provisioning__HealthCheckTimeoutSeconds PROVISIONING_HEALTH_CHECK_TIMEOUT_SECONDS
    map_env Provisioning__MaxLifetimeMinutes PROVISIONING_MAX_LIFETIME_MINUTES
    map_env Provisioning__IdleTimeoutMinutes PROVISIONING_IDLE_TIMEOUT_MINUTES

    # ProvisioningOptions — Cloudflare Tunnel
    map_env Provisioning__Cloudflare__TunnelToken CLOUDFLARE_TUNNEL_TOKEN
    map_env Provisioning__Cloudflare__TunnelToken TUNNEL_TOKEN
    map_env Provisioning__Cloudflare__TunnelName CLOUDFLARE_TUNNEL_NAME
    map_env Provisioning__Cloudflare__TunnelHostname CLOUDFLARE_TUNNEL_HOSTNAME

    # ProvisioningOptions — Google Colab
    map_env Provisioning__Colab__NotebookPath AUTOMAI_COLAB_NOTEBOOK_PATH
    map_env Provisioning__Colab__DefaultSessionName AUTOMAI_COLAB_SESSION
    map_env Provisioning__Colab__DefaultGpuType AUTOMAI_COLAB_GPU
    map_env Provisioning__Colab__CliExecutable AUTOMAI_COLAB_CLI
    map_env Provisioning__Colab__AuthBase64 AUTOMAI_COLAB_AUTH_B64
    map_env Provisioning__Colab__ApiKey AUTOMAI_COLAB_API_KEY
    map_env Provisioning__Colab__Endpoint AUTOMAI_COLAB_ENDPOINT
    map_env Provisioning__Colab__ExecutionTimeoutSeconds AUTOMAI_COLAB_EXECUTION_TIMEOUT_SECONDS

    # ProvisioningOptions — RunPod
    map_env Provisioning__RunPod__ApiBaseUrl RUNPOD_API_BASE_URL
    map_env Provisioning__RunPod__ApiKey RUNPOD_API_KEY
    map_env Provisioning__RunPod__DefaultGpuTypeId RUNPOD_DEFAULT_GPU_TYPE_ID
    map_env Provisioning__RunPod__DefaultVolumeInGb RUNPOD_DEFAULT_VOLUME_GB
    map_env Provisioning__RunPod__DefaultContainerDiskInGb RUNPOD_DEFAULT_CONTAINER_DISK_GB

    # ProvisioningOptions — Vast.ai
    map_env Provisioning__VastAi__ApiBaseUrl VASTAI_API_BASE_URL
    map_env Provisioning__VastAi__ApiKey VASTAI_API_KEY
    map_env Provisioning__VastAi__MaxHourlyPriceUsd VASTAI_MAX_HOURLY_PRICE_USD
    map_env Provisioning__VastAi__DefaultDiskGb VASTAI_DEFAULT_DISK_GB

    # ProvisioningOptions — Lambda Cloud
    map_env Provisioning__LambdaCloud__ApiBaseUrl LAMBDA_API_BASE_URL
    map_env Provisioning__LambdaCloud__ApiKey LAMBDA_API_KEY
    map_env Provisioning__LambdaCloud__DefaultInstanceTypeName LAMBDA_DEFAULT_INSTANCE_TYPE
    map_env Provisioning__LambdaCloud__DefaultRegionName LAMBDA_DEFAULT_REGION
    map_env Provisioning__LambdaCloud__SshKeyName LAMBDA_SSH_KEY_NAME

    # ProvisioningOptions — Kaggle
    map_env Provisioning__Kaggle__CliExecutable AUTOMAI_KAGGLE_CLI
    map_env Provisioning__Kaggle__ApiToken KAGGLE_API_TOKEN
    map_env Provisioning__Kaggle__Username KAGGLE_USERNAME
    map_env Provisioning__Kaggle__KernelSlug AUTOMAI_KAGGLE_KERNEL
    map_env Provisioning__Kaggle__NotebookPath AUTOMAI_KAGGLE_NOTEBOOK_PATH
    map_env Provisioning__Kaggle__DefaultAccelerator AUTOMAI_KAGGLE_ACCELERATOR
    map_env Provisioning__Kaggle__DefaultExecutionMode AUTOMAI_KAGGLE_EXECUTION_MODE
    map_env Provisioning__Kaggle__ExecutionTimeoutSeconds AUTOMAI_KAGGLE_EXECUTION_TIMEOUT_SECONDS
    map_env Provisioning__Kaggle__PollingIntervalSeconds AUTOMAI_KAGGLE_POLLING_INTERVAL_SECONDS
    map_env Provisioning__Kaggle__MaxExecutionAttempts AUTOMAI_KAGGLE_MAX_EXECUTION_ATTEMPTS
    map_env Provisioning__Kaggle__OutputDirectory AUTOMAI_KAGGLE_OUTPUT_DIR

    # ProvisioningOptions — Opt-in AdminConfiguration
    map_env Provisioning__AdminConfiguration__Enabled AUTOMAI_ADMIN_CONFIG_ENABLED
    map_env Provisioning__AdminConfiguration__BootstrapAdminKey AUTOMAI_BOOTSTRAP_ADMIN_KEY
    map_env Provisioning__AdminConfiguration__AllowHttpInDevelopment AUTOMAI_ADMIN_ALLOW_HTTP_IN_DEV

    # WorkflowExecution & Automation Activities
    map_env WorkflowExecution__ExecutionTimeoutSeconds WORKFLOW_EXECUTION_TIMEOUT_SECONDS
    map_env Automation__Http__RequireHttps AUTOMATION_HTTP_REQUIRE_HTTPS
    map_env Automation__Http__AllowPrivateNetworkAddresses AUTOMATION_HTTP_ALLOW_PRIVATE_NETWORKS
    map_env Automation__Http__DefaultTimeoutSeconds AUTOMATION_HTTP_DEFAULT_TIMEOUT_SECONDS
    map_env Automation__Http__MaxTimeoutSeconds AUTOMATION_HTTP_MAX_TIMEOUT_SECONDS
    map_env Automation__Http__MaxRequestBodyBytes AUTOMATION_HTTP_MAX_REQUEST_BODY_BYTES
    map_env Automation__Http__MaxResponseBodyBytes AUTOMATION_HTTP_MAX_RESPONSE_BODY_BYTES
    map_env Automation__Http__MaxRedirects AUTOMATION_HTTP_MAX_REDIRECTS
    map_env Automation__Delay__MinDurationMilliseconds AUTOMATION_DELAY_MIN_MS
    map_env Automation__Delay__MaxDurationMilliseconds AUTOMATION_DELAY_MAX_MS
    map_env Automation__DataTransform__MaxOutputLength AUTOMATION_DATA_TRANSFORM_MAX_OUTPUT_LENGTH

    # ManifestRegistryOptions
    map_env ManifestRegistry__PublicManifestUrl MANIFEST_PUBLIC_URL
    map_env ManifestRegistry__LocalFallbackManifestPath MANIFEST_LOCAL_FALLBACK_PATH
    map_env ManifestRegistry__EnableRemoteSchemaFetch MANIFEST_ENABLE_REMOTE_SCHEMA_FETCH
    map_env ManifestRegistry__SchemaFetchTimeoutSeconds MANIFEST_SCHEMA_FETCH_TIMEOUT_SECONDS
    map_env ManifestRegistry__SchemaCacheDurationMinutes MANIFEST_SCHEMA_CACHE_DURATION_MINUTES
    map_env ManifestRegistry__MaxPublicManifestBytes MANIFEST_MAX_PUBLIC_BYTES
    map_env ManifestRegistry__MaxSubmittedManifestBytes MANIFEST_MAX_SUBMITTED_BYTES
    map_env ManifestRegistry__ServerVersion MANIFEST_SERVER_VERSION
    map_env ManifestRegistry__ServerApiVersion MANIFEST_SERVER_API_VERSION
    map_env ManifestRegistry__DefaultOwnerScope MANIFEST_DEFAULT_OWNER_SCOPE
}

run_api_role() {
    resolve_api_environment
    echo "[AutoMAUI] Starting AutoMAUI.Server in API role on http://${HOST}:${PORT} (GPU not required)..."
    export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://${HOST}:${PORT}}"
    if [[ ${#EXTRA_DOTNET_ENV[@]} -gt 0 ]]; then
        exec env "${EXTRA_DOTNET_ENV[@]}" dotnet /app/server/AutoMAUI.Server.dll
    fi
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
        resolve_api_environment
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
