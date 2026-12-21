#!/usr/bin/env python3
"""Assert that every quoted harness row in a draft record appears verbatim in a run log.

The record quotes check output; a retyped or paraphrased row is a claim nobody can re-derive. This
compares mechanically, so an edit to the draft cannot quietly break the guarantee.

usage: verify-quoted-lines.py <draft.md> <log> [<log> ...]

Extracts every line that begins with `ok`/`FAIL` (with or without the harness's three-space indent)
from the draft and prints the ones no log contains, then exits 1. Quoted lines that do not begin with
those prefixes (prose, `key=value` gate fields) belong in the reader's eye, not here — pass the file
that holds them too if you quote it.
"""
import sys

ROW_PREFIXES = ("   ok ", "   FAIL ", "ok ", "FAIL ")


def main(argv):
    if len(argv) < 3:
        print(__doc__.strip().splitlines()[0], file=sys.stderr)
        print("usage: verify-quoted-lines.py <draft.md> <log> [<log> ...]", file=sys.stderr)
        return 2

    draft = open(argv[1], encoding="utf-8", errors="replace").read()
    logs = []
    for path in argv[2:]:
        logs.append(open(path, encoding="utf-8", errors="replace").read())

    quoted = [line for line in draft.splitlines() if line.startswith(ROW_PREFIXES)]
    missing = [line for line in quoted if not any(line in log for log in logs)]

    print(f"quoted rows: {len(quoted)}, missing from the log(s): {len(missing)}")
    for line in missing:
        print(f"MISSING: {line}")
    return 0 if not missing else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
