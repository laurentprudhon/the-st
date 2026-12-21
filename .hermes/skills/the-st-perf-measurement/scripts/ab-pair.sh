#!/usr/bin/env bash
# ab-pair.sh — adjacent A/B of two prebuilt Release harness trees, ALTERNATING order, at any frame
# count, from any tree. Signed delta = A - B (positive means B is faster).
#
# Usage: ab-pair.sh <binA> <tagA> <binB> <tagB> [pairs] [frames] [workdir]
#   pairs     default 6
#   frames    default 1400 (fold + desktop bar; 800 is only the old G8 pair)
#   workdir   default /opt/data/the-st — pass the WORKTREE being measured: the harness resolves
#             roms/ against the working directory, and a run from the wrong cwd dies before frame 1.
#
# Build each variant once, copy its whole bin/Release/net11.0 tree aside, and never build between runs:
#   cp -r <tree>/tools/validation-harness/bin/Release/net11.0 /opt/data/cache/scratch/bins/A
set -uo pipefail
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

binA=$1; tagA=$2; binB=$3; tagB=$4
pairs=${5:-6}; frames=${6:-1400}; workdir=${7:-/opt/data/the-st}
root=/opt/data/cache/scratch/meas/$(date -u +%Y%m%dT%H%M%SZ)
mkdir -p "$root" || exit 1
cd "$workdir" || exit 1

field() { grep -E "^$2=" "$1/run.state" 2>/dev/null | cut -d= -f2; }
run_one() { rm -rf "$2"; "$1/validation-harness" boot --frames "$frames" --out "$2" > "$2.log" 2>&1; }

for p in $(seq 1 "$pairs"); do
    if [ $((p % 2)) -eq 1 ]; then order="AB"; else order="BA"; fi
    echo "--- pair $p ($order)"
    if [ "$order" = "AB" ]; then
        run_one "$binA" "$root/$tagA-o$p"
        run_one "$binB" "$root/$tagB-o$p"
    else
        run_one "$binB" "$root/$tagB-o$p"
        run_one "$binA" "$root/$tagA-o$p"
    fi
    a=$(field "$root/$tagA-o$p" frame_mean_ms); ad=$(field "$root/$tagA-o$p" frame_mean_on_desktop_ms)
    b=$(field "$root/$tagB-o$p" frame_mean_ms); bd=$(field "$root/$tagB-o$p" frame_mean_on_desktop_ms)
    al=$(field "$root/$tagB-o$p" alloc_mb_per_frame); n=$(field "$root/$tagB-o$p" frame_n)
    printf '  %-10s overall %-7s desktop %-7s | %-10s overall %-7s desktop %-7s | delta=%s  allocB=%s  n=%s  load=%s\n' \
        "$tagA" "$a" "$ad" "$tagB" "$b" "$bd" \
        "$(python3 -c "print(round(float('$a')-float('$b'),2))" 2>/dev/null)" \
        "${al:-?}" "${n:-?}" "$(cut -d' ' -f1 /proc/loadavg)"
done
echo "runs: $root"
