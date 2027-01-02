#!/usr/bin/env python3
"""ablate-reference.py — the #65 ablation matrix: leave each block out, and each block alone.

Every row is the same guest, the same window and the same harness; only the set of blocks in the
program is different. Written to runs/65-abl/results.jsonl, one JSON per run. Two variants (#745):
`low` (frames 2400, window work:1400:2400) and `mono` (frames 1900, window mono:1400:1900), 19 rows
each: full-a, full-b, minus x 8, only x 8, floor.

  --skip A,B  means "the guest has no block A or B" (scripts/make-reference-disk.py --skip).
  minus-X     = every block but X.
  only-X      = X alone.
  floor       = no blocks at all: the poll loop only.
"""

import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
BLOCKS = ["compute", "palette", "blit", "ym", "dma", "timerb", "timera", "disk"]
VARIANTS = ["low", "mono"]


def run(variant, skip, tag):
    args = [sys.executable, os.path.join(HERE, "measure-reference.py"), "--variant", variant,
            "--skip", ",".join(skip), "--tag", f"{variant}-{tag}"]
    print(f"--- {variant} {tag} (skip {','.join(skip) or '-'})", flush=True)
    proc = subprocess.run(args, cwd=ROOT, capture_output=True, text=True)
    if proc.returncode != 0:
        print(f"    FAILED: {proc.stderr[-800:]}", flush=True)


def main():
    which = sys.argv[1] if len(sys.argv) > 1 else "all"
    variants = [sys.argv[2]] if len(sys.argv) > 2 else VARIANTS
    for variant in variants:
        if which in ("all", "full"):
            run(variant, [], "full-a")
            run(variant, [], "full-b")
        if which in ("all", "minus"):
            for block in BLOCKS:
                run(variant, [block], f"minus-{block}")
        if which in ("all", "only"):
            for block in BLOCKS:
                run(variant, [b for b in BLOCKS if b != block], f"only-{block}")
        if which in ("all", "floor"):
            run(variant, BLOCKS, "floor")


if __name__ == "__main__":
    main()
