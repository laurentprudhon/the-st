#!/usr/bin/env python3
"""Compare two `cpu-tests --corpus mame --clocks` dumps, column by column.

  cpu-tests --corpus mame --clocks /tmp/parent.clocks     # on the parent tree
  cpu-tests --corpus mame --clocks /tmp/branch.clocks     # on the branch
  python3 scripts/clocks-column-diff.py /tmp/parent.clocks /tmp/branch.clocks

Used when a ticket redefines a cell an instrument reads (references/field-retirement.md §4): the
frame column is the behaviour, an address or flag column is a reading whose meaning moved with the
register. The counts this prints are what the after-record quotes — never a hand count.
"""
import sys
from collections import Counter


def main(before_path, after_path):
    before = open(before_path).read().splitlines()
    after = open(after_path).read().splitlines()
    if not before or not after:
        sys.exit("one of the dumps is empty")

    columns = before[0].split("\t")
    if after[0].split("\t") != columns:
        sys.exit("the dumps' headers differ:\n  %s\n  %s" % (before[0], after[0]))
    if len(before) != len(after):
        sys.exit(
            "%d and %d records — not the same run's shape (same corpus, same files?)"
            % (len(before) - 1, len(after) - 1)
        )

    sets = Counter()
    per_column = Counter()
    first = {}
    for line_no, (b, a) in enumerate(zip(before[1:], after[1:]), start=2):
        if b == a:
            continue
        bc, ac = b.split("\t"), a.split("\t")
        changed = tuple(c for c, bv, av in zip(columns, bc, ac) if bv != av)
        sets[changed] += 1
        first.setdefault(changed, (line_no, bc, ac))
        for column in changed:
            per_column[column] += 1

    total = len(before) - 1
    moved = sum(sets.values())
    print("records: %d, identical: %d, differing: %d" % (total, total - moved, moved))

    print("per column:")
    for column in columns:
        if per_column[column]:
            print("  %-12s %7d" % (column, per_column[column]))

    print("per changed column set:")
    for changed, count in sets.most_common(12):
        line_no, bc, ac = first[changed]
        print("  %7d x %s" % (count, ", ".join(changed)))
        print("           first at line %d" % line_no)
        print("             before %s" % "\t".join(bc))
        print("             after  %s" % "\t".join(ac))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
