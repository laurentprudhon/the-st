#!/usr/bin/env python3
"""Inventory of the comments pass: one opcode per instruction shape, `--complete`'d.

    python3 scripts/comments-inventory.py [--jobs N] [--out PATH]

The MAME corpus's 41 766 distinct *opcode words* are one per record, not one per shape — the register
fields and the absolute/displacement values vary inside them, and every variant of a shape has the same
listing. So group the records by their operand text with the registers and the literals normalised
(`MOVE.l (A3), D5` → `MOVE.l (An), Dn`) and sweep the first opcode of each group through
`scripts/comment-states.py --complete --op <op> src/TheST.Machine/Cpu/*.cs`.

Prints the opcodes that do not read 0 with the states they still name, aggregated by state; the full
list goes to `--out`. A family the corpus does not carry cannot be inventaried this way, and an opcode
whose listing is empty is **not a script** — the illegal lines have no microcode to name — so it is
counted apart, not as red (`comment-states.py` exits 2 for it).
"""
import argparse
import collections
import concurrent.futures
import glob
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

NORMAL = [
    (re.compile(r"\bD[0-7]\b"), "Dn"),
    (re.compile(r"\bA[0-7]\b"), "An"),
    (re.compile(r"\$[0-9A-Fa-f]+"), "$x"),
    (re.compile(r"-?\d+"), "n"),
]


def shapes():
    """{normalised operand text: (opcode, one real operand text)} — one opcode per instruction shape."""
    seen = {}
    for path in sorted(glob.glob(os.path.join(ROOT, "tests/680x0/mame/*.json"))):
        for record in json.load(open(path)):
            parts = record["name"].split()
            if len(parts) < 3:
                continue
            op = parts[-1].lower()
            if not re.fullmatch(r"[0-9a-f]{4}", op):
                continue
            text = " ".join(parts[1:-1])
            key = text
            for pattern, replacement in NORMAL:
                key = pattern.sub(replacement, key)
            seen.setdefault(key, (op, text))
    return seen


def check(item, files):
    key, (op, text) = item
    done = subprocess.run(
        [sys.executable, os.path.join(ROOT, "scripts/comment-states.py"), "--complete", "--op", op, *files],
        capture_output=True, text=True)
    missing = re.findall(r"listing's `([a-z0-9_#]+ \([0-9a-f]+\))` is not commented", done.stdout)
    return key, op, text, done.returncode, missing


def main():
    parser = argparse.ArgumentParser(description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--jobs", type=int, default=8)
    parser.add_argument("--out", default="/tmp/comments-inventory.txt")
    args = parser.parse_args()

    files = sorted(glob.glob(os.path.join(ROOT, "src/TheST.Machine/Cpu/*.cs")))
    groups = shapes()
    print(f"comments-inventory: {len(groups)} instruction shapes in the corpus", file=sys.stderr)

    red, scripts = {}, {}
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for key, op, text, code, missing in pool.map(lambda kv: check(kv, files), groups.items()):
            if code == 2:
                scripts[key] = (op, text)
            elif code != 0:
                red[key] = (op, text, missing or ["(order test / something else)"])

    with open(args.out, "w") as handle:
        for key in sorted(red):
            op, text, missing = red[key]
            handle.write(f"{op}  {text:<28} {' '.join(missing)}\n")

    print(f"comments-inventory: {len(red)} of {len(groups)} shapes still red -> {args.out}", file=sys.stderr)
    if scripts:
        names = ", ".join(f"{op} {text.strip()}" for op, text in sorted(scripts.values()))
        print(f"comments-inventory: {len(scripts)} shape(s) are not scripts (no listing): {names}",
              file=sys.stderr)
    states = collections.Counter()
    for _, _, missing in red.values():
        for state in missing:
            states[state.split()[0]] += 1
    for state, count in states.most_common():
        print(f"  {count:4d}  {state}")


if __name__ == "__main__":
    main()
