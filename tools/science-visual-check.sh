#!/usr/bin/env bash
# Runs tools/science-visual-check.mjs with Playwright, Chromium and screenshots in <repo>/.tmp, then
# deletes .tmp. Starts the Web app itself unless AGENTICLAB_URL points at a running instance.
# Set AGENTICLAB_KEEP_TMP=1 to keep .tmp (and the screenshots) for inspection.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
scratch="$repo/.tmp/science-check"
web_pid=""

cleanup() {
    if [[ -n "$web_pid" ]]; then
        kill "$web_pid" 2>/dev/null || true
        wait "$web_pid" 2>/dev/null || true
    fi
    if [[ "${AGENTICLAB_KEEP_TMP:-0}" == "1" ]]; then
        echo "Kept $scratch (screenshots in $scratch/screenshots)."
    else
        rm -rf "$repo/.tmp"
    fi
}
trap cleanup EXIT

mkdir -p "$scratch"
export PLAYWRIGHT_BROWSERS_PATH="$scratch/browsers"
npm install --prefix "$scratch" --no-save --package-lock=false --no-audit --no-fund playwright
node "$scratch/node_modules/playwright/cli.js" install chromium

if [[ -z "${AGENTICLAB_URL:-}" ]]; then
    export AGENTICLAB_URL="http://127.0.0.1:5186"
    dotnet run --project "$repo/src/AgenticLab.Web" --urls "$AGENTICLAB_URL" >"$scratch/web.log" 2>&1 &
    web_pid=$!
    echo "Starting Web at $AGENTICLAB_URL (log: $scratch/web.log)..."
    for _ in $(seq 1 120); do
        curl -fs -o /dev/null "$AGENTICLAB_URL/cce-demo" && break
        kill -0 "$web_pid" 2>/dev/null || { cat "$scratch/web.log"; exit 1; }
        sleep 1
    done
fi

AGENTICLAB_SCREENSHOTS="$scratch/screenshots" NODE_PATH="$scratch/node_modules" \
    node "$repo/tools/science-visual-check.mjs"
