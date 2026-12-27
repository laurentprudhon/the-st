#!/usr/bin/env bash
# The guide check on a real guide — the one that lives outside this tree (#565).
#
#   scripts/guide-check.sh                     # every revivals/*/guide in the sibling the-st-software
#   scripts/guide-check.sh <guide-dir>        # one guide directory
#
# `guide build` and `guide check` are `analysis-cli`'s verbs (Analysis/Guide/). The built page of a
# revival guide is the-st-software's file, so it is not a row of scripts/validate.sh (which grades
# this tree only): this script is where the check runs. It never rewrites the page; rebuild it with
#   analysis-cli guide build <guide-dir>
# and commit the page in a the-st-software worktree.
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1

export DOTNET_ROOT="${DOTNET_ROOT:-/opt/data/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

cli=tools/analysis-cli/bin/Release/net11.0/analysis-cli
if [ ! -x "$cli" ]; then
  echo "building analysis-cli (Release)..."
  dotnet build tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo || exit 1
fi

guides=()
if [ "$#" -gt 0 ]; then
  guides=("$@")
else
  for software in "${ST_SOFTWARE:-/opt/data/the-st-software}" "../the-st-software"; do
    for guide in "$software"/revivals/*/guide; do
      [ -d "$guide" ] && guides+=("$guide")
    done
    [ "${#guides[@]}" -gt 0 ] && break
  done
fi

if [ "${#guides[@]}" -eq 0 ]; then
  echo "guide-check: no guide directory (set ST_SOFTWARE or pass one) — skipped"
  exit 0
fi

status=0
for guide in "${guides[@]}"; do
  echo "== $guide"
  if "$cli" guide check "$guide"; then
    echo "   ok" >/dev/null
  else
    status=1
  fi
done
exit "$status"
