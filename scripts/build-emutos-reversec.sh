#!/bin/sh
#
# build-emutos-reversec.sh - regenerate the shipped reversible C project of EmuTOS 1.4 (UK, 256 KB).
#
# The artifact is roms/emutos-1.4/etos256uk-reversec/: the project document `project.json` (manifest,
# declarations, statements, census) decompiled from roms/emutos-1.4/etos256uk.img at base 0x00E00000
# with its own symbols (etos256uk.sym / etos256uk.src), the deterministic gzip `project.json.gz` the
# Emulator assembly embeds for the debugger's `debug-emutos` projection, and GPL-2's LICENSE.txt.
#
# The project is derived from EmuTOS 1.4, which is GPL-2; it stays under GPL-2 (the owner's ruling,
# 2026-12-20) and its LICENSE.txt travels with it. README.md and verify are documentation and the
# one-command gate, written by hand beside the generated files.
#
# Rebuild regenerates project.json and project.json.gz byte-identically (fixed tool, fixed inputs,
# mtime 0 in the gzip header): run `scripts/build-emutos-reversec.sh` and `git diff --exit-code`.
#
# Requirements: the solution built (tools/analysis-cli/bin/Debug/net11.0/analysis-cli) and python3.
# Set ANALYSIS_CLI to use another analysis-cli binary.
set -eu

ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
ROM="$ROOT/roms/emutos-1.4/etos256uk.img"
SYM="$ROOT/roms/emutos-1.4/etos256uk.sym"
SRC="$ROOT/roms/emutos-1.4/etos256uk.src"
OUT="$ROOT/roms/emutos-1.4/etos256uk-reversec"
CLI=${ANALYSIS_CLI:-"$ROOT/tools/analysis-cli/bin/Debug/net11.0/analysis-cli"}

if [ ! -f "$ROM" ] || [ ! -f "$SYM" ] || [ ! -f "$SRC" ]; then
    echo "ERROR: roms/emutos-1.4/etos256uk.img, .sym and .src are required (copy roms/ from the shared tree)" >&2
    exit 1
fi

if [ ! -x "$CLI" ]; then
    echo "ERROR: no analysis-cli at $CLI — build first (dotnet build TheST.sln -c Debug) or set ANALYSIS_CLI" >&2
    exit 1
fi

mkdir -p "$OUT"

# The project document: the symbol-seeded ROM decompile in the v2 notation (one statement per
# instruction, sugars on) — the default emitter since #553; the shipped artifact is v2 since #554.
# `--notation old` remains in the CLI for the projects still on the legacy emitter (#555).
"$CLI" decompile "$ROM" --base 0x00e00000 --symbols "$SYM" --src "$SRC" --out "$OUT/project.json"

# The embedded copy: a gzip with a fixed header (mtime 0, no file name) so a rebuild is byte-identical.
python3 - "$OUT/project.json" "$OUT/project.json.gz" <<'PY'
import gzip
import sys

data = open(sys.argv[1], "rb").read()
open(sys.argv[2], "wb").write(gzip.compress(data, 9, mtime=0))
PY

# The licence: EmuTOS's own GPL-2 text, verbatim (the derived project inherits it).
cp "$ROOT/roms/emutos-1.4/LICENSE.txt" "$OUT/LICENSE.txt"

# The gate: compile --verify the regenerated project document must be equal (exit 0).
verify=$("$CLI" compile --verify "$OUT/project.json")
case $verify in
    *'"equal":true'*) ;;
    *) echo "ERROR: the regenerated project did not round-trip equal: $verify" >&2; exit 1 ;;
esac

echo "regenerated $OUT/project.json ($(wc -c < "$OUT/project.json") bytes) and project.json.gz ($(wc -c < "$OUT/project.json.gz") bytes)"
echo "license: $(wc -c < "$OUT/LICENSE.txt") bytes of GPL-2 (EmuTOS LICENSE.txt, copied verbatim)"
echo "sha256 $(sha256sum "$OUT/project.json" | cut -d' ' -f1)  etos256uk-reversec/project.json"
echo "sha256 $(sha256sum "$OUT/project.json.gz" | cut -d' ' -f1)  etos256uk-reversec/project.json.gz"
