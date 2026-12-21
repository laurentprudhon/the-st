#!/usr/bin/env bash
# ============================================================================================
# mutate-and-run.sh — the falsifier campaign: one deliberate defect at a time.
#
# Every check row owes a red run. This applies a defect to the source, builds, runs the check,
# keeps the log, restores the file and proves the restore by sha256 — so the transcript a record
# quotes is the log, not a retyped summary.
#
# usage:
#   mutate-and-run.sh --file PATH --build 'CMD' --run 'CMD' --mutations LIST [--out DIR]
#
#   --file       the source file the mutations edit (restored after every one)
#   --build      the build command; run from the current directory, must succeed
#   --run        the check command; its stdout is the log the record quotes
#   --mutations  one mutation a line:   name|old|new
#                The line splits at its FIRST and LAST `|`, so `old` and `new` may contain pipes of
#                their own (a C# `||`, a markdown table) but `name` may not. `old` must occur
#                EXACTLY once, or the campaign stops: a mutation that did not apply would
#                otherwise report "restored" and prove nothing.
#   --out        log directory (default: mutations)
#
# Exit: 0 every mutation applied, built, ran and was restored; 1 a build failed (a mutation must
# compile — `if (false)` is a warning-as-error); 3 a mutation did not apply; 4 the restore failed.
#
# A mutation that stays GREEN is a finding about the check, not a pass: the row is asserting
# another path. Add the row that goes red before trusting the set.
# ============================================================================================
set -uo pipefail

file=""; build=""; run=""; list=""; out="mutations"
while [ $# -gt 0 ]; do
    case "$1" in
        --file)      file=$2; shift 2 ;;
        --build)     build=$2; shift 2 ;;
        --run)       run=$2; shift 2 ;;
        --mutations) list=$2; shift 2 ;;
        --out)       out=$2; shift 2 ;;
        *) echo "mutate-and-run: unknown argument '$1'" >&2; exit 2 ;;
    esac
done

if [ -z "$file" ] || [ -z "$build" ] || [ -z "$run" ] || [ -z "$list" ]; then
    echo "usage: mutate-and-run.sh --file PATH --build 'CMD' --run 'CMD' --mutations LIST [--out DIR]" >&2
    exit 2
fi

mkdir -p "$out"
before=$(sha256sum "$file" | cut -d' ' -f1)
backup="$out/.$(basename "$file").orig"
cp "$file" "$backup"
restore() { [ -f "$backup" ] && cp "$backup" "$file"; }
trap restore EXIT INT TERM

status=0
applied=0
while IFS= read -r line || [ -n "$line" ]; do
    [ -z "${line// /}" ] && continue
    case "$line" in \#*) continue ;; esac
    case "$line" in *"|"*"|"*) ;; *)
        echo "== malformed line (needs name|old|new): $line" >&2
        status=3
        break
    esac
    name=${line%%|*}
    rest=${line#*|}
    new=${rest##*|}
    old=${rest%|*}

    if ! python3 - "$file" "$old" "$new" <<'PY'
import sys, pathlib
path, old, new = sys.argv[1], sys.argv[2], sys.argv[3]
text = pathlib.Path(path).read_text()
seen = text.count(old)
if seen != 1:
    print(f"'{old[:60]}' matched {seen} time(s)", file=sys.stderr)
    sys.exit(3)
pathlib.Path(path).write_text(text.replace(old, new, 1))
PY
    then
        echo "== $name: NOT APPLIED — the campaign is void (see above)"
        status=3
        restore
        break
    fi

    applied=$((applied + 1))

    if ! bash -c "$build" >"$out/$name.build.log" 2>&1; then
        echo "== $name: BUILD FAILED — a mutation must compile (see $out/$name.build.log)"
        status=1
        restore
        continue
    fi

    bash -c "$run" >"$out/$name.log" 2>&1
    verdict=$?
    fails=$(grep -c '   FAIL' "$out/$name.log" 2>/dev/null || true)
    echo "== $name: exit $verdict — ${fails:-0} FAIL line(s)"
    grep '   FAIL' "$out/$name.log" 2>/dev/null | cut -c1-160
    if [ "${fails:-0}" = "0" ]; then
        echo "   (green: a finding about the check — this mutation is not the path any row reads)"
    fi

    restore
    after=$(sha256sum "$file" | cut -d' ' -f1)
    if [ "$after" != "$before" ]; then
        echo "== $name: RESTORE FAILED — $file does not match its backup"
        status=4
        break
    fi
done < "$list"

after=$(sha256sum "$file" | cut -d' ' -f1)
echo "== ${applied} mutation(s) applied; restored: $([ "$before" = "$after" ] && echo yes || echo NO)"
[ "$before" = "$after" ] || status=4
rm -f "$backup"
exit $status
