#!/bin/sh
#
# derive-reverse-c-notation.sh - regenerate the instruction equivalence table of #550.
#
# The block between the two markers in design/reverse-c-notation.md is generated from the tree:
# EquivalenceTable samples every first word the decoder produces under a fixed set of extension-word
# probes, renders each instruction as the reversible C statement, lowers it back to words and encodes
# it through InstructionEncoder, and groups the samples by (family, size, modes, spelling template).
#
# The generator is the harness row check-lowering-table --write; this script only finds the binary and
# then grades the result with the same row (the drift check the gate runs).
#
# Requirements: the solution built (tools/validation-harness/bin/Debug/net11.0/validation-harness).
# Set HARNESS to use another validation-harness binary.
set -eu

ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
HARNESS=${HARNESS:-"$ROOT/tools/validation-harness/bin/Debug/net11.0/validation-harness"}
DOC="design/reverse-c-notation.md"

if [ ! -x "$HARNESS" ]; then
    echo "ERROR: no validation-harness at $HARNESS — build first (dotnet build TheST.sln -c Debug) or set HARNESS" >&2
    exit 1
fi

cd "$ROOT"
"$HARNESS" check-lowering-table --write "$DOC"
"$HARNESS" check-lowering-table "$DOC"
