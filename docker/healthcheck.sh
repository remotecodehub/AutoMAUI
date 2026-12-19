#!/usr/bin/env bash
set -Eeuo pipefail

ROLE="${AUTOMAI_CONTAINER_ROLE:-api}"
PORT="${AUTOMAI_SERVER_PORT:-8080}"

if [[ "$ROLE" == "api" ]]; then
    curl -fsS --max-time 5 "http://127.0.0.1:${PORT}/health/ready" >/dev/null
    exit 0
fi

if [[ "$ROLE" == "inference" ]]; then
    if [[ -n "${AUTOMAI_INFERENCE_API_KEY:-}" ]]; then
        printf 'header = "Authorization: Bearer %s"\n' "$AUTOMAI_INFERENCE_API_KEY" | \
            curl -fsS --max-time 5 --config - "http://127.0.0.1:${PORT}/v1/models" >/dev/null
    else
        curl -fsS --max-time 5 "http://127.0.0.1:${PORT}/v1/models" >/dev/null
    fi
    exit 0
fi

exit 1
