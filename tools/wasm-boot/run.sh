#!/usr/bin/env bash
# #170 — publish the browser runner and drive it in headless Chrome.
#
#   tools/wasm-boot/run.sh Debug                    # the correctness build (the folds)
#   tools/wasm-boot/run.sh Release                  # the interpreter lowering
#   tools/wasm-boot/run.sh Release -p:WasmAot=true   # Mono AOT
#
# One-time toolchain, on a host with network (CI is offline by ADR 0010; this host is not):
#   dotnet workload install wasm-tools
#   npm --prefix "$HOME/wasm-tools" install playwright
#   npx --prefix "$HOME/wasm-tools" playwright install chromium
#   export PLAYWRIGHT="$HOME/wasm-tools/node_modules/playwright/index.mjs"
#   export PLAYWRIGHT_BROWSERS_PATH="$HOME/wasm-tools/browsers"   # if you passed it to `playwright install`
#
# The publish output, the browser and the ROM stay out of the tree: `artifacts/` is gitignored.

set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo=$(cd "$here/../.." && pwd)

config=${1:-Release}
shift || true

export DOTNET_ROOT=${DOTNET_ROOT:-/opt/data/.dotnet}
export PATH=$DOTNET_ROOT:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=${DOTNET_SYSTEM_GLOBALIZATION_INVARIANT:-1}
export DOTNET_CLI_TELEMETRY_OPTOUT=${DOTNET_CLI_TELEMETRY_OPTOUT:-1}
export DOTNET_CLI_HOME=${DOTNET_CLI_HOME:-$HOME/.dotnet_home}

out=${OUT:-$here/artifacts/$config}
port=${PORT:-8770}
frames=${FRAMES:-1400}
image=${IMAGE:-$repo/roms/emutos-1.4/etos256uk.img}

if [ ! -f "$image" ]; then
  echo "run.sh: no image at $image — the ROM is a local asset, never committed" >&2
  exit 2
fi

echo "== publish $config -> $out"
dotnet publish "$here/WasmBoot.csproj" -c "$config" -o "$out" "$@"

# The page fetches the image from its own origin; the ROM is copied into the publish output, never
# into the tree.
cp "$image" "$out/wwwroot/etos256uk.img"

echo "== drive $out/wwwroot on port $port, $frames frames"
extra=()
if [ "${ISOLATED:-0}" = "1" ]; then extra+=(--isolated); fi
node "$here/driver.mjs" --dir "$out/wwwroot" --port "$port" --frames "$frames" "${extra[@]}"
