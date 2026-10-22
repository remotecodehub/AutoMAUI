#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$REPO_ROOT"

CONFIGURATION="${1:-Release}"

echo "==> Restoring solution..."
dotnet restore AutoMAUI.slnx

echo "==> Building solution ($CONFIGURATION)..."
dotnet build AutoMAUI.slnx --configuration "$CONFIGURATION" --no-restore

echo "==> Running automated tests ($CONFIGURATION)..."
dotnet test AutoMAUI.slnx --configuration "$CONFIGURATION" --no-build --verbosity normal

echo "==> Build and tests completed successfully!"

