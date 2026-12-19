# ==============================================================================
# AutoMAUI Portable Multi-Role Container Image (Stage 09.01)
# Supports AUTOMAI_CONTAINER_ROLE=api (CPU-only) and AUTOMAI_CONTAINER_ROLE=inference (GPU)
# Never embeds GGUF model weights or credentials into image layers.
# ==============================================================================

ARG DOTNET_SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:11.0.101
ARG DOTNET_ASPNET_IMAGE=mcr.microsoft.com/dotnet/aspnet:11.0.1
ARG LLAMA_BUILD_IMAGE=nvidia/cuda:12.6.3-devel-ubuntu24.04
ARG RUNTIME_BASE_IMAGE=nvidia/cuda:12.6.3-runtime-ubuntu24.04
ARG ENABLE_CUDA=1
ARG LLAMA_CPP_REF=master
ARG CLOUDFLARED_VERSION=2025.2.1

# ------------------------------------------------------------------------------
# Stage 0: Official .NET 11 ASP.NET Core runtime image (avoids shipping SDK in final image)
# ------------------------------------------------------------------------------
FROM ${DOTNET_ASPNET_IMAGE} AS dotnet-runtime

# ------------------------------------------------------------------------------
# Stage 1: Build and publish AutoMAUI.Server (.NET 11)
# ------------------------------------------------------------------------------
FROM ${DOTNET_SDK_IMAGE} AS server-build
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
# Stage 2: Build llama.cpp (llama-server) and acquire official cloudflared binary
# ------------------------------------------------------------------------------
FROM ${LLAMA_BUILD_IMAGE} AS llama-build
ARG ENABLE_CUDA
ARG LLAMA_CPP_REF
ARG CLOUDFLARED_VERSION

ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
    build-essential \
    ca-certificates \
    cmake \
    curl \
    git \
    libcurl4-openssl-dev \
    ninja-build \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /build
RUN git clone --depth 1 --branch "${LLAMA_CPP_REF}" https://github.com/ggml-org/llama.cpp.git llama.cpp

WORKDIR /build/llama.cpp
RUN if [ "${ENABLE_CUDA}" = "1" ]; then \
        cmake -B build -G Ninja \
            -DGGML_CUDA=ON \
            -DLLAMA_BUILD_SERVER=ON \
            -DLLAMA_BUILD_TESTS=OFF \
            -DLLAMA_BUILD_EXAMPLES=OFF \
            -DCMAKE_BUILD_TYPE=Release; \
    else \
        cmake -B build -G Ninja \
            -DGGML_CUDA=OFF \
            -DLLAMA_BUILD_SERVER=ON \
            -DLLAMA_BUILD_TESTS=OFF \
            -DLLAMA_BUILD_EXAMPLES=OFF \
            -DCMAKE_BUILD_TYPE=Release; \
    fi \
    && cmake --build build --target llama-server -j "$(nproc)" \
    && mkdir -p /out/llama/bin /out/llama/lib \
    && cp build/bin/llama-server /out/llama/bin/llama-server \
    && find build/bin -maxdepth 1 -name '*.so*' -exec cp -P {} /out/llama/lib/ \;

RUN curl -fsSL \
    "https://github.com/cloudflare/cloudflared/releases/download/${CLOUDFLARED_VERSION}/cloudflared-linux-amd64" \
    -o /out/cloudflared \
    && chmod +x /out/cloudflared

# ------------------------------------------------------------------------------
# Stage 3: Portable multi-role runtime (AutoMAUI API + llama-server + cloudflared)
# ------------------------------------------------------------------------------
FROM ${RUNTIME_BASE_IMAGE} AS runtime
ENV DEBIAN_FRONTEND=noninteractive

RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates \
    curl \
    jq \
    libgomp1 \
    libicu74 \
    libssl3 \
    && rm -rf /var/lib/apt/lists/*

# Copy .NET 11 ASP.NET Core runtime (not the full SDK) so the image runs both API and inference roles.
COPY --from=dotnet-runtime /usr/share/dotnet /usr/share/dotnet
ENV DOTNET_ROOT=/usr/share/dotnet
ENV PATH="/usr/share/dotnet:/app/llama/bin:${PATH}"
ENV LD_LIBRARY_PATH="/app/llama/lib:${LD_LIBRARY_PATH}"

WORKDIR /app
COPY --from=server-build /out/server /app/server
COPY --from=llama-build /out/llama /app/llama
COPY --from=llama-build /out/cloudflared /usr/local/bin/cloudflared
COPY docker/entrypoint.sh /app/scripts/entrypoint.sh
COPY docker/download-model.sh /app/scripts/download-model.sh
COPY docker/healthcheck.sh /app/scripts/healthcheck.sh

RUN sed -i 's/\r$//' /app/scripts/entrypoint.sh /app/scripts/download-model.sh /app/scripts/healthcheck.sh \
    && chmod +x /app/scripts/entrypoint.sh /app/scripts/download-model.sh /app/scripts/healthcheck.sh \
    && mkdir -p /models /data

# Portable runtime defaults (override via environment variables / provider secret injection)
ENV AUTOMAI_CONTAINER_ROLE=api \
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
    CMD ["/app/scripts/healthcheck.sh"]

ENTRYPOINT ["/app/scripts/entrypoint.sh"]
