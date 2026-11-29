#!/usr/bin/env bash
# ============================================================================================
# scripts/check-real-images.sh — the loader against real disks, and against Hatari's readers.
#
# The gate cannot hold this row: a disk image is copyrighted, so none is vendored (research/
# floppy-media-and-images.md §13), and no CI can fetch one (ADR 0010). What *can* be committed is
# the instrument and the oracle, and this script runs both over whatever directory of images the
# session has to hand — a scratch cache outside the tree, never this repository.
#
#   scripts/check-real-images.sh <dir> [<dir>...]
#
# For every .st, .msa and .dim it compares the loader's decoded sector image with the one Hatari's
# own readers produce (tools/image-oracle/oracle.c: MSA_UnCompress, DIM_ReadDisk's 32-byte strip,
# and the .st identity), byte for byte. For every .stx it prints the loader's report — geometry, the
# six flags, the sector counts and the root directory — because a .stx has no sector-image oracle in
# Hatari (its FDC reads the descriptors, not the stream), and the semantic witness there is the
# filesystem: real filenames cannot come out of a wrong track/side/sector mapping.
#
# NOT a gate row. Exit code 0 = every comparable file agreed.
# ============================================================================================
set -uo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root" || exit 1

export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null 2>&1; then
    for candidate in /opt/data/.dotnet /opt/data/dotnet "$HOME/dotnet" /usr/share/dotnet; do
        [ -x "$candidate/dotnet" ] && PATH="$candidate:$PATH" && break
    done
fi
export DOTNET_ROOT="${DOTNET_ROOT:-$(dirname "$(command -v dotnet)")}"

if [ $# -eq 0 ]; then
    echo "usage: check-real-images.sh <dir> [<dir>...]   (a scratch cache of images, never the tree)" >&2
    exit 2
fi

harness="$root/tools/validation-harness/bin/Debug/net11.0/validation-harness"
if [ ! -x "$harness" ]; then
    echo "check-real-images: build the solution in Debug first (dotnet build TheST.sln)" >&2
    exit 2
fi

work="$root/runs/real-images/$(date -u +%Y%m%dT%H%M%SZ)"
mkdir -p "$work"

oracle="$work/oracle"
if ! gcc -O2 -o "$oracle" "$root/tools/image-oracle/oracle.c" >"$work/oracle-build.log" 2>&1; then
    echo "check-real-images: the oracle did not build — see $work/oracle-build.log" >&2
    exit 2
fi

pass=0
fail=0
for dir in "$@"; do
    [ -d "$dir" ] || { echo "no such directory: $dir" >&2; fail=$((fail + 1)); continue; }

    while IFS= read -r image; do
        name=$(basename "$image")
        case "${name,,}" in
            *.st|*.msa|*.dim)
                "$oracle" "$image" "$work/$name.oracle.st" >/dev/null 2>&1
                "$harness" image-report --st-out "$work/$name.ours.st" "$image" >"$work/$name.report.log" 2>&1
                if cmp -s "$work/$name.ours.st" "$work/$name.oracle.st"; then
                    printf '   ok    %-52s %10s bytes, identical to Hatari\n' "$name" "$(stat -c%s "$work/$name.oracle.st")"
                    pass=$((pass + 1))
                else
                    printf '   FAIL  %-52s differs from Hatari\n' "$name"
                    cmp "$work/$name.ours.st" "$work/$name.oracle.st" 2>&1 | head -2
                    fail=$((fail + 1))
                fi
                ;;
            *.stx|*.stt)
                # No sector-image oracle: Hatari reads the descriptors. Print what the loader made of it.
                if "$harness" image-report "$image" >"$work/$name.report.log" 2>&1; then
                    geometry=$(grep -a '^geometry' "$work/$name.report.log" | sed 's/^geometry *//')
                    tracks=$(grep -a '^tracks ' "$work/$name.report.log" | sed 's/^tracks *//')
                    printf '   ok    %-52s %s\n' "$name" "$geometry"
                    printf '         %s\n' "$tracks"
                    pass=$((pass + 1))
                else
                    printf '   FAIL  %-52s the loader refused it — see %s\n' "$name" "$work/$name.report.log"
                    fail=$((fail + 1))
                fi
                ;;
        esac
    done < <(find "$dir" -maxdepth 1 -type f \( -iname '*.st' -o -iname '*.msa' -o -iname '*.dim' \
                                                   -o -iname '*.stx' -o -iname '*.stt' \) | sort)
done

echo
echo "real images — $pass agreed, $fail failed (reports in ${work#"$root"/})"
[ "$fail" -eq 0 ]
