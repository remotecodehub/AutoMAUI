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
    && rm -rf /var/lib/apt/lists/*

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

RUN sed -i 's/\r$//' /app/scripts/entrypoint.sh \
    && chmod 0755 /app/scripts/entrypoint.sh \
    && mkdir -p /models /data

# Portable runtime defaults (override via environment variables / provider secret injection)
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
    AUTOMAI_TUNNEL_MODE=none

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
