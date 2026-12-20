# ==============================================================================
# AutoMAUI Portable Multi-Role Container Image (Stage 09.01 / Stage 04 Prebuilt)
# Target architecture: linux/amd64
# Supports:
#   - AUTOMAI_CONTAINER_ROLE=api (CPU-only) | inference (GPU)
#   - AUTOMAI_INFERENCE_BACKEND=cuda (default) | vulkan
# Uses pinned official precompiled llama.cpp binaries (no source compilation).
# Never embeds GGUF model weights or credentials into image layers.
# ==============================================================================

ARG DOTNET_SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:11.0.101
ARG DOTNET_ASPNET_IMAGE=mcr.microsoft.com/dotnet/aspnet:11.0.1
ARG RUNTIME_BASE_IMAGE=nvidia/cuda:12.8.1-runtime-ubuntu24.04
ARG LLAMA_CPP_RELEASE=b13523
ARG LLAMA_CUDA_ASSET=llama-b13523-bin-ubuntu-cuda-12.8-x64.tar.gz
ARG LLAMA_VULKAN_ASSET=llama-b13523-bin-ubuntu-vulkan-x64.tar.gz
ARG CLOUDFLARED_VERSION=2025.2.1

# ------------------------------------------------------------------------------
# Stage 0: Official .NET 11 ASP.NET Core runtime image (avoids shipping SDK)
# ------------------------------------------------------------------------------
FROM --platform=linux/amd64 ${DOTNET_ASPNET_IMAGE} AS dotnet-runtime

# ------------------------------------------------------------------------------
# Stage 1: Build and publish AutoMAUI.Server (.NET 11.0.101)
# ------------------------------------------------------------------------------
FROM --platform=linux/amd64 ${DOTNET_SDK_IMAGE} AS server-build
WORKDIR /src

COPY global.json ./
COPY manifest/automaui.manifest.json ./manifest/automaui.manifest.json
COPY src/server/AutoMAUI.Server.Domain/AutoMAUI.Server.Domain.csproj src/server/AutoMAUI.Server.Domain/
COPY src/server/AutoMAUI.Server.Application/AutoMAUI.Server.Application.csproj src/server/AutoMAUI.Server.Application/
COPY src/server/AutoMAUI.Server.Infrastructure/AutoMAUI.Server.Infrastructure.csproj src/server/AutoMAUI.Server.Infrastructure/
COPY src/server/AutoMAUI.Server.Composition/AutoMAUI.Server.Composition.csproj src/server/AutoMAUI.Server.Composition/
COPY src/server/AutoMAUI.Server/AutoMAUI.Server.csproj src/server/AutoMAUI.Server/

RUN dotnet restore src/server/AutoMAUI.Server/AutoMAUI.Server.csproj

COPY src/server/ src/server/
RUN dotnet publish src/server/AutoMAUI.Server/AutoMAUI.Server.csproj \
    -c Release \
    --no-restore \
    -o /out/server

# ------------------------------------------------------------------------------
# Stage 2: Download pinned official precompiled llama-server (CUDA + Vulkan) and cloudflared
# ------------------------------------------------------------------------------
FROM --platform=linux/amd64 ubuntu:24.04 AS binary-fetch
ARG LLAMA_CPP_RELEASE
ARG LLAMA_CUDA_ASSET
ARG LLAMA_VULKAN_ASSET
ARG CLOUDFLARED_VERSION

ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates \
    curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /tmp/fetch

# Download and extract official CUDA 12.8 precompiled llama-server and co-located backend plugins/shared libraries
RUN curl -fsSL --retry 3 --retry-delay 5 \
    "https://github.com/ggml-org/llama.cpp/releases/download/${LLAMA_CPP_RELEASE}/${LLAMA_CUDA_ASSET}" \
    -o /tmp/fetch/llama-cuda.tar.gz \
    && mkdir -p /tmp/fetch/cuda /out/llama/cuda \
    && tar -xzf /tmp/fetch/llama-cuda.tar.gz -C /tmp/fetch/cuda \
    && LLAMA_BIN="$(find /tmp/fetch/cuda -type f -name 'llama-server' | head -n 1)" \
    && test -n "${LLAMA_BIN}" \
    && cp "${LLAMA_BIN}" /out/llama/cuda/llama-server \
    && chmod 0755 /out/llama/cuda/llama-server \
    && find /tmp/fetch/cuda \( -type f -o -type l \) -name '*.so*' -exec cp -P {} /out/llama/cuda/ \; \
    && rm -rf /tmp/fetch/llama-cuda.tar.gz /tmp/fetch/cuda

# Download and extract official Vulkan precompiled llama-server and co-located backend plugins/shared libraries
RUN curl -fsSL --retry 3 --retry-delay 5 \
    "https://github.com/ggml-org/llama.cpp/releases/download/${LLAMA_CPP_RELEASE}/${LLAMA_VULKAN_ASSET}" \
    -o /tmp/fetch/llama-vulkan.tar.gz \
    && mkdir -p /tmp/fetch/vulkan /out/llama/vulkan \
    && tar -xzf /tmp/fetch/llama-vulkan.tar.gz -C /tmp/fetch/vulkan \
    && LLAMA_BIN="$(find /tmp/fetch/vulkan -type f -name 'llama-server' | head -n 1)" \
    && test -n "${LLAMA_BIN}" \
    && cp "${LLAMA_BIN}" /out/llama/vulkan/llama-server \
    && chmod 0755 /out/llama/vulkan/llama-server \
    && find /tmp/fetch/vulkan \( -type f -o -type l \) -name '*.so*' -exec cp -P {} /out/llama/vulkan/ \; \
    && rm -rf /tmp/fetch/llama-vulkan.tar.gz /tmp/fetch/vulkan

# Download official cloudflared binary
RUN curl -fsSL --retry 3 --retry-delay 5 \
    "https://github.com/cloudflare/cloudflared/releases/download/${CLOUDFLARED_VERSION}/cloudflared-linux-amd64" \
    -o /out/cloudflared \
    && chmod 0755 /out/cloudflared

# ------------------------------------------------------------------------------
# Stage 3: Portable multi-role runtime (AutoMAUI API + CUDA/Vulkan llama-server + cloudflared)
# ------------------------------------------------------------------------------
FROM --platform=linux/amd64 ${RUNTIME_BASE_IMAGE} AS runtime
ENV DEBIAN_FRONTEND=noninteractive

RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates \
    curl \
    jq \
    libcurl4t64 \
    libgomp1 \
    libicu74 \
    libssl3 \
    libvulkan1 \
    mesa-vulkan-drivers \
    python3 \
    python3-venv \
    && python3 -m venv /opt/colab-cli \
    && /opt/colab-cli/bin/pip install --no-cache-dir google-colab-cli \
    && ln -sf /opt/colab-cli/bin/colab /usr/local/bin/colab \
    && rm -rf /var/lib/apt/lists/* /root/.cache/pip

# Enable both CUDA compute and NVIDIA Vulkan ICD exposure under NVIDIA Container Toolkit
ENV NVIDIA_VISIBLE_DEVICES=all \
    NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics

# Copy .NET 11 ASP.NET Core runtime (not the full SDK)
COPY --from=dotnet-runtime /usr/share/dotnet /usr/share/dotnet
ENV DOTNET_ROOT=/usr/share/dotnet
ENV PATH="/usr/share/dotnet:${PATH}"

WORKDIR /app
COPY --from=server-build /out/server /app/server
COPY --from=binary-fetch /out/llama/cuda /app/llama/cuda
COPY --from=binary-fetch /out/llama/vulkan /app/llama/vulkan
COPY --from=binary-fetch /out/cloudflared /usr/local/bin/cloudflared
COPY docker/entrypoint.sh /app/scripts/entrypoint.sh
COPY docs/server/colab/automaui_gguf_inference.ipynb /app/docs/server/colab/automaui_gguf_inference.ipynb
COPY docs/server/kaggle/automaui_gguf_inference.ipynb /app/docs/server/kaggle/automaui_gguf_inference.ipynb

RUN sed -i 's/\r$//' /app/scripts/entrypoint.sh \
    && chmod 0755 /app/scripts/entrypoint.sh \
    && mkdir -p /models /data /data/keys \
    && test -f /app/docs/server/colab/automaui_gguf_inference.ipynb \
    && jq -e '.cells | map(select(.cell_type == "code") | .id) as $ids | ["automaui-colab-config","automaui-colab-install","automaui-colab-model","automaui-colab-start-server","automaui-colab-tunnel","automaui-colab-verify"] | all(. as $req | $ids | index($req) != null)' /app/docs/server/colab/automaui_gguf_inference.ipynb >/dev/null \
    && test -f /app/docs/server/kaggle/automaui_gguf_inference.ipynb \
    && jq -e '.cells | length > 0' /app/docs/server/kaggle/automaui_gguf_inference.ipynb >/dev/null \
    && command -v colab >/dev/null \
    && colab --help >/dev/null

# Portable runtime defaults (non-secret; override via runtime env vars / provider secret injection)
# Flat-to-hierarchical (.NET __) resolution for runtime overrides and secrets is performed in /app/scripts/entrypoint.sh.
# Never embed secrets, passwords, API keys, or tokens into image layers.
ENV AUTOMAI_CONTAINER_ROLE=api \
    AUTOMAI_INFERENCE_BACKEND=cuda \
    AUTOMAI_SCALAR_ENABLED=false \
    AUTOMAI_SERVER_HOST=0.0.0.0 \
    AUTOMAI_SERVER_PORT=8080 \
    AUTOMAI_MODELS_DIR=/models \
    AUTOMAI_CONTEXT_SIZE=4096 \
    AUTOMAI_GPU_LAYERS=-1 \
    AUTOMAI_STARTUP_TIMEOUT=300 \
    AUTOMAI_LOG_LEVEL=Information \
    AUTOMAI_ALLOW_CPU_FALLBACK=false \
    AUTOMAI_TUNNEL_MODE=none \
    AUTOMAI_GGUF_VERBOSE=false \
    ASPNETCORE_ENVIRONMENT=Production \
    AllowedHosts=* \
    Logging__LogLevel__Default=Information \
    Logging__LogLevel__Microsoft.AspNetCore=Warning \
    Logging__LogLevel__Microsoft.Hosting.Lifetime=Information \
    Server__ServiceName=AutoMAUI.Server \
    Server__ShutdownTimeoutSeconds=30 \
    Server__EnableHttpsRedirection=false \
    Database__ConnectionString="Data Source=/data/automaui.db;Cache=Shared;Foreign Keys=True;" \
    Database__AutoMigrateOnStartup=true \
    SecretProtection__KeyDirectory=/data/keys \
    SecretProtection__RequireHttpsForRemoteApi=true \
    SecretProtection__AutoImportLegacyEnvSecretsOnStartup=true \
    Jwt__Issuer=AutoMAUI.Server \
    Jwt__Audience=AutoMAUI.Client \
    Jwt__AccessTokenExpirationMinutes=60 \
    Jwt__ClockSkewSeconds=30 \
    BootstrapAdmin__RequireEmailDeliveryOnBootstrap=true \
    Smtp__Port=587 \
    Smtp__FromName="AutoMAUI Server" \
    Smtp__UseStartTls=true \
    Smtp__TimeoutMilliseconds=15000 \
    Inference__Provider=Disabled \
    Inference__RequestTimeoutSeconds=30 \
    Inference__ConnectionTimeoutSeconds=10 \
    Inference__HealthCheckTimeoutSeconds=10 \
    Inference__WarmUpTimeoutSeconds=60 \
    Inference__RequireHttpsForRemoteEndpoints=true \
    Inference__MaxRequestCharacters=16384 \
    Inference__MaxResponseBytes=65536 \
    Inference__MaxConcurrentRequests=2 \
    Inference__SupportsModelWarmUp=true \
    Inference__Embedded__Backend=Cpu \
    Inference__Embedded__AllowCpuFallback=false \
    Inference__Embedded__ContextSize=4096 \
    Inference__Embedded__GpuLayerCount=0 \
    Inference__Embedded__MaxTokens=512 \
    Inference__Embedded__Temperature=0.0 \
    Inference__Embedded__TopP=0.95 \
    Inference__Embedded__Seed=42 \
    Inference__Embedded__UseJsonGrammar=true \
    ModelStorage__ModelsDirectory=/models \
    ModelStorage__Revision=main \
    ModelStorage__HuggingFaceBaseUrl=https://huggingface.co \
    ModelStorage__MinimumValidFileSizeBytes=1048576 \
    ModelStorage__DownloadTimeoutSeconds=1800 \
    Provisioning__DefaultDockerImage=ghcr.io/remotecodehub/automaui-inference:latest \
    Provisioning__DefaultModelRepoId=Qwen/Qwen2.5-1.5B-Instruct-GGUF \
    Provisioning__DefaultModelFilename=qwen2.5-1.5b-instruct-q4_k_m.gguf \
    Provisioning__DefaultModelRevision=main \
    Provisioning__DefaultContextSize=4096 \
    Provisioning__DefaultGpuLayers=-1 \
    Provisioning__ProviderApiTimeoutSeconds=30 \
    Provisioning__HealthCheckTimeoutSeconds=15 \
    Provisioning__Colab__NotebookPath=/app/docs/server/colab/automaui_gguf_inference.ipynb \
    Provisioning__Colab__DefaultSessionName=automaui-inference \
    Provisioning__Colab__DefaultGpuType=T4 \
    Provisioning__Colab__CliExecutable=colab \
    Provisioning__Colab__ExecutionTimeoutSeconds=300 \
    Provisioning__RunPod__ApiBaseUrl=https://rest.runpod.io/v1 \
    Provisioning__RunPod__DefaultGpuTypeId="NVIDIA GeForce RTX 4090" \
    Provisioning__RunPod__DefaultVolumeInGb=40 \
    Provisioning__RunPod__DefaultContainerDiskInGb=30 \
    Provisioning__VastAi__ApiBaseUrl=https://console.vast.ai/api/v0 \
    Provisioning__VastAi__MaxHourlyPriceUsd=1.50 \
    Provisioning__VastAi__DefaultDiskGb=40 \
    Provisioning__LambdaCloud__ApiBaseUrl=https://cloud.lambdalabs.com/api/v1 \
    Provisioning__LambdaCloud__DefaultInstanceTypeName=gpu_1x_a10 \
    Provisioning__LambdaCloud__DefaultRegionName=us-east-1 \
    Provisioning__Kaggle__CliExecutable=kaggle \
    Provisioning__Kaggle__NotebookPath=/app/docs/server/kaggle/automaui_gguf_inference.ipynb \
    Provisioning__Kaggle__DefaultAccelerator=NvidiaTeslaT4 \
    Provisioning__Kaggle__DefaultExecutionMode=Programmatic \
    Provisioning__Kaggle__ExecutionTimeoutSeconds=600 \
    Provisioning__Kaggle__PollingIntervalSeconds=15 \
    Provisioning__Kaggle__MaxExecutionAttempts=2 \
    Provisioning__AdminConfiguration__Enabled=false \
    Provisioning__AdminConfiguration__AllowHttpInDevelopment=false \
    WorkflowExecution__ExecutionTimeoutSeconds=60 \
    Automation__Http__RequireHttps=true \
    Automation__Http__AllowPrivateNetworkAddresses=false \
    Automation__Http__DefaultTimeoutSeconds=10 \
    Automation__Http__MaxTimeoutSeconds=30 \
    Automation__Http__MaxRequestBodyBytes=65536 \
    Automation__Http__MaxResponseBodyBytes=262144 \
    Automation__Http__MaxRedirects=3 \
    Automation__Delay__MinDurationMilliseconds=0 \
    Automation__Delay__MaxDurationMilliseconds=30000 \
    Automation__DataTransform__MaxOutputLength=4096 \
    ManifestRegistry__PublicManifestUrl=https://manifest.automaui.tech/automaui.manifest.json \
    ManifestRegistry__EnableRemoteSchemaFetch=false \
    ManifestRegistry__SchemaFetchTimeoutSeconds=10 \
    ManifestRegistry__SchemaCacheDurationMinutes=60 \
    ManifestRegistry__MaxPublicManifestBytes=524288 \
    ManifestRegistry__MaxSubmittedManifestBytes=65536 \
    ManifestRegistry__ServerVersion=0.4.0 \
    ManifestRegistry__ServerApiVersion=v1 \
    ManifestRegistry__DefaultOwnerScope=default

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=10s --start-period=60s --retries=3 \
    CMD if [ "${AUTOMAI_CONTAINER_ROLE:-api}" = "api" ]; then \
          curl -fsS --max-time 5 "http://127.0.0.1:${AUTOMAI_SERVER_PORT:-8080}/health/ready" >/dev/null; \
        elif [ -n "${AUTOMAI_INFERENCE_API_KEY:-}" ]; then \
          printf 'header = "Authorization: Bearer %s"\n' "${AUTOMAI_INFERENCE_API_KEY}" | curl -fsS --max-time 5 --config - "http://127.0.0.1:${AUTOMAI_SERVER_PORT:-8080}/v1/models" >/dev/null; \
        else \
          curl -fsS --max-time 5 "http://127.0.0.1:${AUTOMAI_SERVER_PORT:-8080}/v1/models" >/dev/null; \
        fi

ENTRYPOINT ["/app/scripts/entrypoint.sh"]
