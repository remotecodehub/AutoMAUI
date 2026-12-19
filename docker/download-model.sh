#!/usr/bin/env bash
set -Eeuo pipefail

# ==============================================================================
# AutoMAUI Hugging Face GGUF Model Provisioner (Stage 09.01)
# - Supports local cached GGUF files without repeated downloads
# - Supports authenticated public/private Hugging Face downloads via HF_TOKEN
# - Passes HF_TOKEN via curl stdin config (never via CLI args or logs)
# - Uses atomic temp file + rename to handle interrupted transfers safely
# ==============================================================================

MODELS_DIR="${AUTOMAI_MODELS_DIR:-/models}"
MODEL_PATH="${AUTOMAI_MODEL_PATH:-}"
HF_REPO_ID="${HF_REPO_ID:-}"
HF_FILENAME="${HF_FILENAME:-}"
HF_REVISION="${HF_REVISION:-main}"

mkdir -p "$MODELS_DIR"

if [[ -n "$MODEL_PATH" ]]; then
    TARGET_PATH="$MODEL_PATH"
elif [[ -n "$HF_FILENAME" ]]; then
    TARGET_PATH="$MODELS_DIR/$HF_FILENAME"
else
    echo "[AutoMAUI][ERROR] Either AUTOMAI_MODEL_PATH or HF_FILENAME must be set." >&2
    exit 1
fi

# Reuse valid cached local GGUF file when present and non-empty (> 1 MB).
if [[ -f "$TARGET_PATH" ]]; then
    FILE_SIZE="$(stat -c%s "$TARGET_PATH" 2>/dev/null || wc -c < "$TARGET_PATH")"
    if [[ "$FILE_SIZE" -gt 1048576 ]]; then
        echo "[AutoMAUI] Reusing validated local GGUF model at $TARGET_PATH ($FILE_SIZE bytes)." >&2
        printf '%s\n' "$TARGET_PATH"
        exit 0
    fi
    echo "[AutoMAUI][WARN] Existing model file at $TARGET_PATH is incomplete ($FILE_SIZE bytes); re-downloading." >&2
    rm -f "$TARGET_PATH"
fi

if [[ -z "$HF_REPO_ID" || -z "$HF_FILENAME" ]]; then
    echo "[AutoMAUI][ERROR] Local model not found at '$TARGET_PATH' and HF_REPO_ID/HF_FILENAME are not configured." >&2
    exit 1
fi

DOWNLOAD_URL="https://huggingface.co/${HF_REPO_ID}/resolve/${HF_REVISION}/${HF_FILENAME}"
TEMP_PATH="${TARGET_PATH}.part.$$"
trap 'rm -f "$TEMP_PATH"' EXIT

echo "[AutoMAUI] Downloading GGUF model '${HF_REPO_ID}/${HF_FILENAME}' (revision '${HF_REVISION}')..." >&2

CURL_ARGS=(
    --fail
    --location
    --retry 3
    --retry-delay 5
    --connect-timeout 30
    --output "$TEMP_PATH"
)

if [[ -n "${HF_TOKEN:-}" ]]; then
    # Inject bearer header via stdin config so HF_TOKEN never appears in process arguments or logs.
    printf 'header = "Authorization: Bearer %s"\n' "$HF_TOKEN" | \
        curl "${CURL_ARGS[@]}" --config - "$DOWNLOAD_URL"
else
    curl "${CURL_ARGS[@]}" "$DOWNLOAD_URL"
fi

if [[ ! -s "$TEMP_PATH" ]]; then
    echo "[AutoMAUI][ERROR] Downloaded model file is empty." >&2
    exit 1
fi

DOWNLOADED_SIZE="$(stat -c%s "$TEMP_PATH" 2>/dev/null || wc -c < "$TEMP_PATH")"
if [[ "$DOWNLOADED_SIZE" -le 1048576 ]]; then
    echo "[AutoMAUI][ERROR] Downloaded artifact is unexpectedly small ($DOWNLOADED_SIZE bytes); verify HF_TOKEN and repository filename." >&2
    exit 1
fi

mv -f "$TEMP_PATH" "$TARGET_PATH"
trap - EXIT

echo "[AutoMAUI] Model downloaded and verified: $TARGET_PATH ($DOWNLOADED_SIZE bytes)." >&2
printf '%s\n' "$TARGET_PATH"
