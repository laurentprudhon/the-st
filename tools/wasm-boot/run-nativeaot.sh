#!/usr/bin/env bash
# #170 — publish the NativeAOT-LLVM browser runner and drive it in headless Chrome.
#
#   tools/wasm-boot/run-nativeaot.sh Release    # ~12.6 ms/frame, 827 KB brotli-11
#   tools/wasm-boot/run-nativeaot.sh Debug      # correctness build (verifies both folds)
#
# Prerequisites:
#   - .NET 10 SDK (for net10.0-browser) + `dotnet workload install wasm-tools` (for Emscripten)
#   - Playwright + Chromium (see tools/wasm-boot/run.sh)
#   - Network on first restore (`Microsoft.DotNet.ILCompiler.LLVM` on dotnet-experimental feed)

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

# Locate the Emscripten packs installed by `dotnet workload install wasm-tools`.
em_sdk=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NET.Runtime.Emscripten.*.Sdk.linux-x64/*/tools 2>/dev/null | sort -V | tail -1 || true)
em_node=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NET.Runtime.Emscripten.*.Node.linux-x64/*/tools/bin 2>/dev/null | sort -V | tail -1 || true)
em_cache=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NET.Runtime.Emscripten.*.Cache.linux-x64/*/tools/emscripten/cache 2>/dev/null | sort -V | tail -1 || true)

if [ -z "$em_sdk" ] || [ -z "$em_node" ] || [ -z "$em_cache" ]; then
  echo "run-nativeaot.sh: Emscripten packs not found under $DOTNET_ROOT/packs — run 'dotnet workload install wasm-tools'" >&2
  exit 2
fi

out=${OUT:-$here/artifacts/nativeaot-$config}
port=${PORT:-8775}
frames=${FRAMES:-1400}
image=${IMAGE:-$repo/roms/emutos-1.4/etos256uk.img}

if [ ! -f "$image" ]; then
  echo "run-nativeaot.sh: no image at $image — the ROM is a local asset, never committed" >&2
  exit 2
fi

echo "== publish NativeAOT-LLVM ($config) -> $out"
dotnet publish "$here/nativeaot/WasmNativeAot.csproj" -c "$config" -r browser-wasm \
  -p:EmscriptenSdkToolsPath="$em_sdk" \
  -p:EmscriptenUpstreamBinPath="$em_sdk/bin" \
  -p:EmscriptenNodeBinPath="$em_node/" \
  -p:EmscriptenCacheSdkCacheDir="$em_cache" \
  -o "$out" "$@"

if [ "$config" = "Release" ] && [ "${WASM_OPT:-1}" = "1" ] && [ -x "$em_sdk/bin/wasm-opt" ]; then
  echo "== wasm-opt -O3 $out/dotnet.native.wasm"
  "$em_sdk/bin/wasm-opt" -O3 \
    --enable-simd --enable-exception-handling --enable-reference-types \
    --enable-multivalue --enable-bulk-memory --enable-nontrapping-float-to-int \
    "$out/dotnet.native.wasm" -o "$out/dotnet.native.wasm"
fi

cp "$here/nativeaot/wwwroot/index.html" "$here/nativeaot/wwwroot/main.js" "$out/"
cp "$image" "$out/etos256uk.img"

echo "== drive $out on port $port, $frames frames"
extra=()
if [ "${ISOLATED:-0}" = "1" ]; then extra+=(--isolated); fi
node "$here/driver.mjs" --dir "$out" --port "$port" --frames "$frames" "${extra[@]}"
