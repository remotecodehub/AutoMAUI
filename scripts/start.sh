#!/usr/bin/env bash
set -Eeuo pipefail

# ============================================================
# AutoMAUI - Colab GPU Inference + Server launcher
# ============================================================

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

NOTEBOOK="$REPO_ROOT/docs/server/colab/automaui_gguf_inference.ipynb"
SERVER_PROJECT="$REPO_ROOT/src/server/AutoMAUI.Server/AutoMAUI.Server.csproj"
ENV_FILE="$REPO_ROOT/.env"

GPU="${AUTOMAI_COLAB_GPU:-T4}"
SESSION="automaui-$(date +%s)"

TEMP_DIR="$(mktemp -d)"
TEMP_NOTEBOOK="$TEMP_DIR/inference.ipynb"
OUTPUT_NOTEBOOK="$TEMP_DIR/inference_output.ipynb"

KEEP_SESSION="${AUTOMAI_COLAB_KEEP_SESSION:-true}"

# ============================================================
# Helpers
# ============================================================

log() {
    printf '\n\033[1;34m[AutoMAUI]\033[0m %s\n' "$*"
}

fail() {
    printf '\n\033[1;31m[ERROR]\033[0m %s\n' "$*" >&2
    exit 1
}

cleanup() {
    rm -rf "$TEMP_DIR"
}

trap cleanup EXIT

# ============================================================
# Dependencies
# ============================================================

install_dependencies() {

    log "Checking Linux dependencies..."

    if ! command -v sudo >/dev/null 2>&1; then
        fail "sudo is required."
    fi

    sudo apt-get update

    sudo apt-get install -y \
        python3 \
        python3-pip \
        python3-venv \
        pipx \
        curl \
        jq \
        ca-certificates

    if ! command -v colab >/dev/null 2>&1; then

        log "Installing Google Colab CLI..."

        pipx install google-colab-cli

        pipx ensurepath

        export PATH="$HOME/.local/bin:$PATH"
    fi

    command -v colab >/dev/null 2>&1 ||
        fail "Google Colab CLI installation failed."

    command -v dotnet >/dev/null 2>&1 ||
        fail ".NET SDK is required."

}

# ============================================================
# Validation
# ============================================================

validate_repository() {

    [[ -f "$NOTEBOOK" ]] ||
        fail "Notebook not found: $NOTEBOOK"

    [[ -f "$SERVER_PROJECT" ]] ||
        fail "Server project not found: $SERVER_PROJECT"

    [[ -f "$REPO_ROOT/AutoMAUI.slnx" ]] ||
        fail "AutoMAUI.slnx not found."

}

# ============================================================
# API Key
# ============================================================

generate_api_key() {

    log "Generating temporary inference API key..."

    API_KEY="$(python3 -c 'import secrets; print(secrets.token_urlsafe(48))')"

}

# ============================================================
# Prepare notebook
# ============================================================

prepare_notebook() {

    log "Preparing notebook..."

    python3 - "$NOTEBOOK" "$TEMP_NOTEBOOK" "$API_KEY" <<'PY'

import json
import pathlib
import sys

source, target, api_key = sys.argv[1:]

notebook = json.loads(
    pathlib.Path(source).read_text(encoding="utf-8")
)

code_cells = [
    cell for cell in notebook["cells"]
    if cell.get("cell_type") == "code"
]

if len(code_cells) < 7:
    raise RuntimeError(
        f"Expected at least 7 code cells, found {len(code_cells)}"
    )

# Keep markdown introduction and exactly seven code cells.
selected = []
code_count = 0

for cell in notebook["cells"]:

    if cell.get("cell_type") == "code":

        code_count += 1

        if code_count > 7:
            break

    selected.append(cell)

notebook["cells"] = selected

config_cell = next(
    (
        cell for cell in notebook["cells"]
        if cell.get("id") == "automaui-colab-config"
    ),
    None
)

if config_cell is None:
    raise RuntimeError("Configuration cell not found.")

source_code = "".join(config_cell["source"])

source_code = source_code.replace(
    "USE_API_KEY = False",
    "USE_API_KEY = True"
)

old = (
    'API_KEY = getpass("Enter optional temporary API key '
    '(never committed): ").strip() if USE_API_KEY else ""'
)

new = f"API_KEY = {api_key!r} if USE_API_KEY else ''"

if old not in source_code:
    raise RuntimeError("API_KEY assignment was not found.")

source_code = source_code.replace(old, new)

config_cell["source"] = source_code.splitlines(keepends=True)

pathlib.Path(target).write_text(
    json.dumps(notebook, ensure_ascii=False),
    encoding="utf-8"
)

print("Notebook prepared successfully.")

PY

}

# ============================================================
# Colab runtime
# ============================================================

start_colab() {

    log "Creating Colab GPU runtime: $GPU"

    colab new \
        --gpu "$GPU" \
        --session "$SESSION"

    log "Executing first seven notebook cells..."

    colab exec \
        --session "$SESSION" \
        --file "$TEMP_NOTEBOOK"

    [[ -f "$OUTPUT_NOTEBOOK" ]] ||
        fail "Colab execution output was not generated."

}

# ============================================================
# Extract endpoint
# ============================================================

extract_endpoint() {

    log "Extracting Cloudflare endpoint..."

    ENDPOINT="$(python3 - "$OUTPUT_NOTEBOOK" <<'PY'

import json
import re
import sys

notebook = json.load(open(sys.argv[1], encoding="utf-8"))

output = []

for cell in notebook.get("cells", []):
    for item in cell.get("outputs", []):
        text = item.get("text", [])
        if isinstance(text, list):
            output.extend(text)
        else:
            output.append(text)

        data = item.get("data", {})
        text_plain = data.get("text/plain", [])
        if isinstance(text_plain, list):
            output.extend(text_plain)
        else:
            output.append(text_plain)

content = "".join(map(str, output))
match = re.search(
    r"https://[a-zA-Z0-9-]+\.trycloudflare\.com",
    content
)

if not match:
    raise SystemExit("Cloudflare URL was not found.")

print(match.group(0))

PY
)"

    [[ -n "$ENDPOINT" ]] ||
        fail "Endpoint extraction failed."
    log "Endpoint: $ENDPOINT"

}

# ============================================================
# Verify inference
# ============================================================

verify_endpoint() {
    log "Checking public inference endpoint..."
    python3 - "$ENDPOINT" "$API_KEY" <<'PY'
import json
import sys
import urllib.request

endpoint, api_key = sys.argv[1:]

request = urllib.request.Request(
    endpoint.rstrip("/") + "/v1/models",
    headers={
        "Authorization": f"Bearer {api_key}"
    }
)

with urllib.request.urlopen(request, timeout=30) as response:
    payload = json.load(response)

if not payload.get("data"):
    raise RuntimeError("No models returned by inference endpoint.")

print("Inference readiness verified.")
PY
}

# ============================================================
# Update .env
# ============================================================

update_environment() {
    log "Updating .env..."
    python3 - "$ENV_FILE" "$ENDPOINT" "$API_KEY" <<'PY'
import pathlib
import sys

env_file = pathlib.Path(sys.argv[1])
endpoint, api_key = sys.argv[2:]

updates = {
    "Inference__Provider": "OpenAiCompatibleHttp",
    "Inference__Endpoint": endpoint,
    "Inference__ApiKey": api_key,
    "Inference__ModelId": "qwen2.5-1.5b-instruct-q4_k_m.gguf",
}

lines = (
    env_file.read_text(encoding="utf-8").splitlines()
    if env_file.exists()
    else []
)

for key, value in updates.items():
    lines = [
        line for line in lines
        if not line.lstrip().startswith(key + "=")
    ]
    lines.append(f"{key}={value}")

env_file.write_text(
    "\n".join(lines) + "\n",
    encoding="utf-8"
)

env_file.chmod(0o600)
print(".env updated.")
PY
}

# ============================================================
# Start server
# ============================================================

start_server() {
    log "Loading environment..."
    set -a
    [[ ! -f "$ENV_FILE" ]] || source "$ENV_FILE"
    set +a
    # Override with freshly generated session values.
    export Inference__Provider="OpenAiCompatibleHttp"
    export Inference__Endpoint="$ENDPOINT"
    export Inference__ApiKey="$API_KEY"
    export Inference__ModelId="qwen2.5-1.5b-instruct-q4_k_m.gguf"
    export ASPNETCORE_URLS="http://0.0.0.0:5055"
    log "Starting AutoMAUI.Server..."
    cd "$REPO_ROOT"

    printf '\n'
    printf 'Colab session: %s\n' "$SESSION"
    printf 'Inference endpoint: %s\n' "$ENDPOINT"
    printf 'Server: %s\n' "$ASPNETCORE_URLS"
    printf '\n'
    printf 'Colab shutdown command: colab stop -s %s\n' "$SESSION"
    dotnet run \
        --project "$SERVER_PROJECT" \
        --no-launch-profile \
        --urls "$ASPNETCORE_URLS"
}

# ============================================================
# Main
# ============================================================

main() {
    validate_repository
    install_dependencies
    generate_api_key
    prepare_notebook
    start_colab
    extract_endpoint
    verify_endpoint
    update_environment
    start_server
}

main "$@"