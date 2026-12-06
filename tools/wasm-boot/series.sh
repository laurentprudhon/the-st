#!/usr/bin/env bash
# #170 slice 2 — two lowerings, three passes each, alternating order.
#
# The order alternates (A B, B A, A B, ...) because a laptop host drifts across a session
# (turbo/thermal) and a fixed order credits the second binary with the drift. Each pass is its own
# browser, so nothing is carried in a cache from the previous pass; the page's own MEASURE lines are
# the datum.
#
#   tools/wasm-boot/series.sh <dirA> <tagA> <dirB> <tagB> [passes] [frames]
#
# Prints, per pass: the tag, the loadavg, and the frame mean — then the per-tag means. Every run's
# full log is kept under $LOGS so a discarded pass can be quoted.

set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
dirA=$1; tagA=$2; dirB=$3; tagB=$4
passes=${5:-3}
frames=${6:-1400}
port=${PORT:-8780}
logs=${LOGS:-/opt/data/cache/scratch/wasm-boot/series}

mkdir -p "$logs"

run() {
  local tag=$1 dir=$2 pass=$3
  local log="$logs/$tag-$pass.log"
  local extra=()
  if [ -n "${OBSERVER:-}" ]; then extra+=(--observer "$OBSERVER"); fi
  echo "== pass $pass: $tag"
  node "$here/driver.mjs" --dir "$dir/wwwroot" --port "$port" --frames "$frames" "${extra[@]}" > "$log" 2>&1 || {
    echo "!! $tag pass $pass failed — see $log"
    tail -5 "$log"
    return 1
  }
  local load mean desk
  load=$(sed -n 's/^DRIVER: loadavg //p' "$log" | head -1)
  mean=$(awk -F'\t' '$2=="frame_mean_ms" {print $3}' "$log" | head -1)
  desk=$(awk -F'\t' '$2=="frame_mean_on_desktop_ms" {print $3}' "$log" | head -1)
  echo "   loadavg $load   frame_mean $mean ms   desktop $desk ms"
  echo "$tag $pass $load $mean $desk" >> "$logs/summary.txt"
}

: > "$logs/summary.txt"
for pass in $(seq 1 "$passes"); do
  if [ $((pass % 2)) -eq 1 ]; then
    run "$tagA" "$dirA" "$pass"
    run "$tagB" "$dirB" "$pass"
  else
    run "$tagB" "$dirB" "$pass"
    run "$tagA" "$dirA" "$pass"
  fi
done

echo
echo "== summary ($logs/summary.txt)"
awk '{ count[$1]++; sum[$1]+=$8; if (min[$1]=="" || $8<min[$1]) min[$1]=$8; if ($8>max[$1]) max[$1]=$8 }
     END { for (tag in count) printf "%-14s n=%d  mean %.3f ms  min %.3f  max %.3f\n", tag, count[tag], sum[tag]/count[tag], min[tag], max[tag] }' "$logs/summary.txt" | sort
echo
echo "== every pass"
column -t "$logs/summary.txt" 2>/dev/null || cat "$logs/summary.txt"
