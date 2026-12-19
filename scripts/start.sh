#!/usr/bin/env bash
set -Eeuo pipefail

# ============================================================
# AutoMAUI - Colab GPU Inference launcher
# ============================================================

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

NOTEBOOK="$REPO_ROOT/docs/server/colab/automaui_gguf_inference.ipynb"
SERVER_PROJECT="$REPO_ROOT/src/server/AutoMAUI.Server/AutoMAUI.Server.csproj"
ENV_FILE="$REPO_ROOT/.env"

GPU="${AUTOMAI_COLAB_GPU:-T4}"
SESSION="${AUTOMAI_COLAB_SESSION:-automaui-inference}"

COLAB_AUTH_KEY="AUTOMAI_COLAB_AUTH_B64"
ADC_FILE="$HOME/.config/automaui/colab-adc.json"
GCLOUD_ADC_FILE="$HOME/.config/gcloud/application_default_credentials.json"

MODEL_ID="qwen2.5-1.5b-instruct-q4_k_m.gguf"

TEMP_DIR="$(mktemp -d)"
TEMP_NOTEBOOK="$TEMP_DIR/inference.ipynb"
OUTPUT_NOTEBOOK="$TEMP_DIR/inference_output.ipynb"

MODE="start"

# ============================================================
# Helpers
# ============================================================

log() {
    printf '\n\033[1;34m[AutoMAUI]\033[0m %s\n' "$*"
}

warn() {
    printf '\n\033[1;33m[WARNING]\033[0m %s\n' "$*" >&2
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
# Arguments
# ============================================================

parse_arguments() {
    if [[ $# -gt 1 ]]; then
        fail "Usage: $0 [--status|-s|--reset]"
    fi

    case "${1:-}" in
        "")
            MODE="start"
            ;;
        --status|-s)
            MODE="status"
            ;;
        --reset)
            MODE="reset"
            ;;
        *)
            fail "Unknown argument: $1"
            ;;
    esac
}

# ============================================================
# .env access
# ============================================================

read_env_value() {
    local key="$1"

    python3 - "$ENV_FILE" "$key" <<'PY'
import ast
import pathlib
import sys

path = pathlib.Path(sys.argv[1])
key = sys.argv[2]

if not path.exists():
    raise SystemExit(0)

for line in path.read_text(encoding="utf-8").splitlines():
    stripped = line.strip()

    if not stripped or stripped.startswith("#"):
        continue

    name, separator, value = stripped.partition("=")

    if not separator or name.strip() != key:
        continue

    value = value.strip()

    if len(value) >= 2 and value[0] == value[-1] and value[0] in ("'", '"'):
        try:
            value = ast.literal_eval(value)
        except Exception:
            value = value[1:-1]

    print(value)
    break
PY
}

require_env_value() {
    local key="$1"
    local value

    value="$(read_env_value "$key")"

    if [[ -z "$value" ]]; then
        fail "Missing required .env variable: $key"
    fi

    printf '%s' "$value"
}

# ============================================================
# .env updates
# ============================================================

update_env_value() {
    local key="$1"
    local value="$2"

    python3 - "$ENV_FILE" "$key" "$value" <<'PY'
import pathlib
import sys

path = pathlib.Path(sys.argv[1])
key = sys.argv[2]
value = sys.argv[3]

lines = (
    path.read_text(encoding="utf-8").splitlines()
    if path.exists()
    else []
)

updated = []
found = False

for line in lines:
    stripped = line.lstrip()

    if stripped.startswith(key + "="):
        if not found:
            updated.append(f'{key}="{value}"')
            found = True
        continue

    updated.append(line)

if not found:
    updated.append(f'{key}="{value}"')

path.write_text(
    "\n".join(updated) + "\n",
    encoding="utf-8"
)

path.chmod(0o600)

print(f"Updated {key}.")
PY
}

remove_env_value() {
    local key="$1"

    python3 - "$ENV_FILE" "$key" <<'PY'
import pathlib
import sys

path = pathlib.Path(sys.argv[1])
key = sys.argv[2]

if not path.exists():
    raise SystemExit(0)

lines = path.read_text(encoding="utf-8").splitlines()

lines = [
    line for line in lines
    if not line.lstrip().startswith(key + "=")
]

path.write_text(
    "\n".join(lines) + "\n",
    encoding="utf-8"
)

path.chmod(0o600)

print(f"Removed {key}.")
PY
}

# ============================================================
# Dependencies
# ============================================================

install_dependencies() {
    log "Checking required commands..."

    local missing=()

    for command in \
        python3 \
        curl \
        jq \
        gpg \
        colab \
        gcloud \
        dotnet
    do
        if ! command -v "$command" >/dev/null 2>&1; then
            missing+=("$command")
        fi
    done

    if [[ ${#missing[@]} -eq 0 ]]; then
        log "All required commands are available."
        return
    fi

    log "Missing commands: ${missing[*]}"

    if ! command -v apt-get >/dev/null 2>&1; then
        fail "apt-get is unavailable. Install the missing dependencies manually."
    fi

    if ! command -v sudo >/dev/null 2>&1; then
        fail "sudo is required to install missing dependencies."
    fi

    local packages=()

    command -v python3 >/dev/null 2>&1 || packages+=(python3)
    python3 -m pip --version >/dev/null 2>&1 || packages+=(python3-pip)
    python3 -m venv --help >/dev/null 2>&1 || packages+=(python3-venv)

    command -v pipx >/dev/null 2>&1 || packages+=(pipx)
    command -v curl >/dev/null 2>&1 || packages+=(curl)
    command -v jq >/dev/null 2>&1 || packages+=(jq)
    command -v gpg >/dev/null 2>&1 || packages+=(gnupg)
    command -v ca-certificates >/dev/null 2>&1 || packages+=(ca-certificates)

    # Install Google Cloud CLI only when necessary.
    if ! command -v gcloud >/dev/null 2>&1; then
        log "Configuring Google Cloud CLI repository..."

        sudo install -d -m 0755 /usr/share/keyrings

        curl -fsSL \
            https://packages.cloud.google.com/apt/doc/apt-key.gpg |
            sudo gpg --dearmor --yes \
                -o /usr/share/keyrings/cloud.google.gpg

        sudo chmod 644 /usr/share/keyrings/cloud.google.gpg

        echo "deb [signed-by=/usr/share/keyrings/cloud.google.gpg] https://packages.cloud.google.com/apt cloud-sdk main" |
            sudo tee /etc/apt/sources.list.d/google-cloud-sdk.list >/dev/null

        packages+=(google-cloud-cli)
    fi

    # Check all package requirements before invoking apt.
    if [[ ${#packages[@]} -gt 0 ]]; then
        log "Installing missing packages: ${packages[*]}"

        sudo apt-get update

        sudo apt-get install -y "${packages[@]}"
    fi

    export PATH="$HOME/.local/bin:$PATH"

    if ! command -v colab >/dev/null 2>&1; then
        log "Installing Google Colab CLI..."

        if ! command -v pipx >/dev/null 2>&1; then
            fail "pipx is required to install Google Colab CLI."
        fi

        pipx install google-colab-cli
        pipx ensurepath

        export PATH="$HOME/.local/bin:$PATH"
    fi

    command -v colab >/dev/null 2>&1 ||
        fail "Google Colab CLI installation failed."

    command -v gcloud >/dev/null 2>&1 ||
        fail "Google Cloud CLI installation failed."

    command -v dotnet >/dev/null 2>&1 ||
        fail ".NET SDK is required."

    log "Dependency validation completed."
}

# ============================================================
# Repository validation
# ============================================================

validate_repository() {
    [[ -f "$NOTEBOOK" ]] ||
        fail "Notebook not found: $NOTEBOOK"

    [[ -f "$SERVER_PROJECT" ]] ||
        fail "Server project not found: $SERVER_PROJECT"

    [[ -f "$REPO_ROOT/AutoMAUI.slnx" ]] ||
        fail "AutoMAUI.slnx not found."

    [[ -f "$ENV_FILE" ]] ||
        fail ".env file not found: $ENV_FILE"

    chmod 600 "$ENV_FILE"
}

# ============================================================
# Credentials
# ============================================================

load_runtime_credentials() {
    log "Loading runtime credentials from .env..."

    HF_TOKEN="$(require_env_value HF_TOKEN)"
    API_KEY="$(require_env_value AUTOMAI_COLAB_API_KEY)"

    export HF_TOKEN
    export API_KEY

    log "HF_TOKEN and AUTOMAI_COLAB_API_KEY are configured."
}

# ============================================================
# ADC authentication
# ============================================================

load_colab_auth() {
    local encoded

    encoded="$(read_env_value "$COLAB_AUTH_KEY")"

    [[ -n "$encoded" ]] || return 1

    mkdir -p "$(dirname "$ADC_FILE")"
    chmod 700 "$(dirname "$ADC_FILE")"

    if ! printf '%s' "$encoded" |
        base64 --decode > "$ADC_FILE" 2>/dev/null
    then
        rm -f "$ADC_FILE"
        return 1
    fi

    if ! python3 - "$ADC_FILE" <<'PY'
import json
import pathlib
import sys

data = json.loads(pathlib.Path(sys.argv[1]).read_text())

if not data.get("refresh_token"):
    raise SystemExit(1)

if not data.get("client_id"):
    raise SystemExit(1)
PY
    then
        rm -f "$ADC_FILE"
        return 1
    fi

    chmod 600 "$ADC_FILE"

    export GOOGLE_APPLICATION_CREDENTIALS="$ADC_FILE"

    return 0
}

persist_colab_auth() {
    [[ -f "$GCLOUD_ADC_FILE" ]] ||
        fail "Google ADC credentials were not generated."

    local encoded

    encoded="$(base64 -w 0 "$GCLOUD_ADC_FILE")"

    update_env_value "$COLAB_AUTH_KEY" "$encoded"

    load_colab_auth ||
        fail "Unable to restore the generated ADC credentials."
}

authorize_colab() {
    log "Starting Google Cloud ADC authentication..."

    mkdir -p "$(dirname "$GCLOUD_ADC_FILE")"

    # Do not let an old custom ADC file interfere with the login.
    unset GOOGLE_APPLICATION_CREDENTIALS

    gcloud auth application-default login \
        --scopes=openid,https://www.googleapis.com/auth/cloud-platform,https://www.googleapis.com/auth/userinfo.email,https://www.googleapis.com/auth/colaboratory

    persist_colab_auth
}

ensure_colab_auth() {
    if ! load_colab_auth; then
        authorize_colab
    fi

    log "Validating Colab authentication..."

    if ! colab --auth=adc sessions >/dev/null 2>&1; then
        warn "Stored ADC credentials were rejected."
        authorize_colab

        colab --auth=adc sessions >/dev/null ||
            fail "Colab authentication validation failed."
    fi

    log "Colab authentication is valid."
}

# ============================================================
# Session management
# ============================================================

session_status() {
    colab --auth=adc status -s "$SESSION"
}

ensure_session() {
    log "Checking Colab session: $SESSION"

    if session_status >/dev/null 2>&1; then
        log "Existing Colab session is available."
        return
    fi

    # Remove stale local session records before allocating.
    colab --auth=adc sessions || true

    log "Allocating GPU runtime: $GPU"

    if ! colab --auth=adc new \
        --gpu "$GPU" \
        -s "$SESSION"
    then
        colab --auth=adc sessions || true

        fail "Colab runtime allocation failed. Check available sessions and GPU quota."
    fi
}

# ============================================================
# Notebook preparation
# ============================================================

prepare_notebook() {
    log "Preparing notebook..."

    python3 - "$NOTEBOOK" "$TEMP_NOTEBOOK" <<'PY'
import json
import pathlib
import sys

source, target = sys.argv[1:]

notebook = json.loads(
    pathlib.Path(source).read_text(encoding="utf-8")
)

required_ids = {
    "automaui-colab-config",
    "automaui-colab-install",
    "automaui-colab-model",
    "automaui-colab-start-server",
    "automaui-colab-tunnel",
    "automaui-colab-verify",
}

found_ids = {
    cell.get("id")
    for cell in notebook.get("cells", [])
    if cell.get("cell_type") == "code"
}

missing = required_ids - found_ids

if missing:
    raise RuntimeError(
        f"Notebook is missing required cells: {sorted(missing)}"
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

pathlib.Path(target).write_text(
    json.dumps(notebook, ensure_ascii=False),
    encoding="utf-8"
)

print("Notebook prepared.")
PY
}

# ============================================================
# Execute notebook
# ============================================================

execute_notebook() {
    log "Executing inference notebook..."

    if ! colab --auth=adc exec \
        -s "$SESSION" \
        --file "$TEMP_NOTEBOOK" \
        --timeout 90 \
        --env "HF_TOKEN=$HF_TOKEN" \
        --env "AUTOMAI_COLAB_API_KEY=$API_KEY"
    then
        fail "Notebook execution failed. Inspect the cell error above."
    fi

    [[ -f "$OUTPUT_NOTEBOOK" ]] ||
        fail "Notebook output was not generated."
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

    log "Endpoint discovered: $ENDPOINT"
}

# ============================================================
# Local endpoint verification
# ============================================================

verify_endpoint() {
    log "Verifying public inference endpoint..."

    python3 - "$ENDPOINT" "$API_KEY" <<'PY'
import json
import sys
import time
import urllib.error
import urllib.request

endpoint, api_key = sys.argv[1:]

url = endpoint.rstrip("/") + "/v1/models"

headers = {
    "Authorization": f"Bearer {api_key}"
}

last_error = None

for attempt in range(1, 13):
    request = urllib.request.Request(
        url,
        headers=headers
    )

    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            payload = json.load(response)

        if not payload.get("data"):
            raise RuntimeError("No models returned.")

        print("Inference endpoint verified.")
        print(json.dumps(payload, indent=2))
        break

    except urllib.error.HTTPError as error:
        if error.code in (401, 403):
            raise RuntimeError(
                "Inference API key was rejected."
            ) from error

        last_error = error

    except Exception as error:
        last_error = error

    print(f"Attempt {attempt}/12 failed: {last_error}")

    if attempt < 12:
        time.sleep(5)

else:
    raise RuntimeError(
        "Inference endpoint did not become ready."
    ) from last_error
PY
}

# ============================================================
# Update only the endpoint
# ============================================================

update_endpoint() {
    log "Updating AUTOMAI_COLAB_ENDPOINT..."

    update_env_value AUTOMAI_COLAB_ENDPOINT "$ENDPOINT"

    log "Other credentials and settings were preserved."
}

# ============================================================
# Status mode
# ============================================================

run_status() {
    log "Running inference healthcheck only..."

    load_runtime_credentials

    ENDPOINT="$(require_env_value AUTOMAI_COLAB_ENDPOINT)"

    ensure_colab_auth

    session_status ||
        fail "Colab session is not active. Run ./scripts/start.sh first."

    colab --auth=adc exec \
        -s "$SESSION" \
        --file "$TEMP_NOTEBOOK" \
        --cells automaui-colab-verify \
        --timeout 120 \
        --env "AUTOMAI_COLAB_ENDPOINT=$ENDPOINT" \
        --env "AUTOMAI_COLAB_API_KEY=$API_KEY"

    log "Healthcheck completed."
}

# ============================================================
# Reset mode
# ============================================================

reset_authentication() {
    log "Resetting Colab authentication..."

    # Stop only the AutoMAUI session.
    if command -v colab >/dev/null 2>&1 &&
       load_colab_auth
    then
        if session_status >/dev/null 2>&1; then
            colab --auth=adc stop -s "$SESSION" || true
        fi
    fi

    # Revoke Google ADC.
    if command -v gcloud >/dev/null 2>&1; then
        unset GOOGLE_APPLICATION_CREDENTIALS

        gcloud auth application-default revoke --quiet || true
    fi

    rm -f "$ADC_FILE"
    rm -f "$GCLOUD_ADC_FILE"

    remove_env_value "$COLAB_AUTH_KEY"

    log "Colab authentication reset."
    log "HF_TOKEN and AUTOMAI_COLAB_API_KEY were preserved."
    log "The next normal execution will request authentication again."
}

# ============================================================
# Start server
# ============================================================

start_server() {
    log "Starting AutoMAUI.Server..."

    export Inference__Provider="OpenAiCompatibleHttp"
    export Inference__Endpoint="$ENDPOINT"
    export Inference__ApiKey="$API_KEY"
    export Inference__ModelId="$MODEL_ID"

    export ASPNETCORE_URLS="http://0.0.0.0:5055"

    cd "$REPO_ROOT"

    printf '\n'
    printf 'Colab session: %s\n' "$SESSION"
    printf 'Inference endpoint: %s\n' "$ENDPOINT"
    printf 'Server: %s\n' "$ASPNETCORE_URLS"
    printf '\n'
    printf 'Colab shutdown command:\n'
    printf 'colab --auth=adc stop -s %s\n' "$SESSION"
    printf '\n'

    dotnet run \
        --project "$SERVER_PROJECT" \
        --no-launch-profile \
        --urls "$ASPNETCORE_URLS"
}

# ============================================================
# Main
# ============================================================

main() {
    parse_arguments "$@"

    if [[ "$MODE" == "reset" ]]; then
        reset_authentication
        return
    fi

    validate_repository
    install_dependencies
    ensure_colab_auth

    if [[ "$MODE" == "status" ]]; then
        prepare_notebook
        run_status
        return
    fi

    load_runtime_credentials

    ensure_session
    prepare_notebook
    execute_notebook

    extract_endpoint
    verify_endpoint
    update_endpoint

    start_server
}

main "$@"
