#!/usr/bin/env python3
"""The words the part traps on and this decode executes (#154, FINDINGS row 92).

Two independent tables, applied to `tests/680x0/decode-golden.txt`:

  · `tests/680x0/68000.official.json` — MAME's vendored decode map: a hex key per word,
    the mnemonic text, or the **string** "None" (not `null` — `is None` silently matches
    nothing and reports zero, which is how this census was first read wrong).
  · `research/vendor/m68000/m68000.lst` — the listing the core is transcribed from, 1 528
    terms with their masks, applied as a PLA (`word & mask == opcode`). `linea`/`linef` are
    excluded from the instruction side: the listing carries them as terms, not instructions.

Output: the two totals, the one word between them, and the queue by family and by dispatch
site (the golden's `handler` column), so a slice's size is known before it is written.

    python3 scripts/decode-illegal-census.py [--golden PATH] [--map PATH] [--listing PATH]

The listing is not carried by a fresh worktree (`research/vendor/` is fetched), so the
listing half is skipped with a note when the path is absent.
"""

import argparse
import collections
import json
import os
import sys


def load_golden(path):
    rows = []
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            opcode, family, handler, trap = line.rstrip("\n").split("\t")
            rows.append((int(opcode, 16), family, handler, trap))
    return rows


def load_map(path):
    with open(path, encoding="utf-8") as handle:
        table = json.load(handle)
    # the values are the mnemonic *strings*; "None" is the map's word for "no instruction"
    return lambda opcode: table.get(f"{opcode:04x}", "None") == "None"


def load_listing(path):
    """The listing as a PLA: a word with no term is a word the part does not decode."""
    terms = []
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            fields = line.split()
            if len(fields) < 3 or fields[0].startswith("#"):
                continue
            opcode, mask, mnemonic = int(fields[0], 16), int(fields[1], 16), fields[2]
            if mnemonic not in ("linea", "linef"):
                terms.append((opcode, mask))
    covered = bytearray(0x10000)
    for opcode, mask in terms:
        for word in range(0x10000):
            if word & mask == opcode:
                covered[word] = 1
    return terms, (lambda opcode: not covered[opcode])


def table(counter, columns=3, width=22):
    items = counter.most_common()
    rows = (len(items) + columns - 1) // columns
    lines = []
    for row in range(rows):
        cells = []
        for column in range(columns):
            index = row + column * rows
            cells.append(f"{items[index][0]} {items[index][1]}".ljust(width) if index < len(items) else "")
        lines.append("  " + " ".join(cells).rstrip())
    return "\n".join(lines)


def main():
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--golden", default=os.path.join(root, "tests/680x0/decode-golden.txt"))
    parser.add_argument("--map", default=os.path.join(root, "tests/680x0/68000.official.json"))
    parser.add_argument("--listing", default=os.path.join(root, "research/vendor/m68000/m68000.lst"))
    args = parser.parse_args()

    rows = load_golden(args.golden)
    if len(rows) != 0x10000:
        sys.exit(f"{args.golden} has {len(rows)} lines, expected 65 536")

    nothing = load_map(args.map)
    by_map = [(opcode, family, handler) for opcode, family, handler, _ in rows if nothing(opcode)]
    named = [(opcode, family, handler) for opcode, family, handler in by_map if family != "Illegal"]
    reverse = [(opcode, family) for opcode, family, _, _ in rows if not nothing(opcode) and family == "Illegal"]

    print(f"map:     {len(named):>5} words no term claims and this decode names a family for; {len(reverse)} the reverse")

    listing_set = set()
    if os.path.exists(args.listing):
        terms, no_term = load_listing(args.listing)
        listing_named = [opcode for opcode, _, _ in named if no_term(opcode)]
        listing_set = {opcode for opcode, _, _ in named if no_term(opcode)}
        print(f"listing: {len(terms):>5} instruction terms; {len(listing_named):>5} words no term claims and this decode names a family for")
        only_map = sorted({opcode for opcode, _, _ in named} - listing_set)
        print(f"between: {[f'0x{opcode:04x}' for opcode in only_map]} (the listing's own illegal term, if any)")
    else:
        print(f"listing: absent at {args.listing} — skipped (research/vendor/ is not in a fresh worktree)")

    families = collections.Counter(family for _, family, _ in named)
    sites = collections.Counter(handler for _, _, handler in named)
    print(f"\n{named.__len__()} words, {len(families)} families — the slice queue (disjoint, they sum to the total):")
    print(table(families))
    print(f"\nby dispatch site ({len(sites)}):")
    print(table(sites, columns=3, width=30))


if __name__ == "__main__":
    try:
        main()
    except BrokenPipeError:            # `| head` closed the pipe; not an error
        os._exit(0)
