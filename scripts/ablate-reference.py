#!/usr/bin/env python3
"""ablate-reference.py — the #65 ablation matrix: leave each block out, and each block alone.

Every row is the same guest, the same window (frames 1400..2400) and the same harness; only the
set of blocks in programs is different. Written to runs/65-abl/results.jsonl, one JSON per run.

  --skip A,B  means "the guest has no block A or B" (scripts/make-reference-disk.py --skip).
  minus-X     = every block but X.
  only-X      = X alone.
  floor       = no blocks at all: the _frclock poll loop only.
"""

import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
BLOCKS = ["compute", "palette", "blit", "ym", "dma", "timerb", "disk"]


def run(skip, tag):
    args = [sys.executable, os.path.join(HERE, "measure-reference.py"), "--skip", ",".join(skip),
            "--tag", tag]
    print(f"--- {tag} (skip {','.join(skip) or '-'})", flush=True)
    proc = subprocess.run(args, cwd=ROOT, capture_output=True, text=True)
    if proc.returncode != 0:
        print(f"    FAILED: {proc.stderr[-800:]}", flush=True)


def main():
    which = sys.argv[1] if len(sys.argv) > 1 else "all"
    if which in ("all", "full"):
        run([], "full-a")
        run([], "full-b")
    if which in ("all", "minus"):
        for block in BLOCKS:
            run([block], f"minus-{block}")
    if which in ("all", "only"):
        for block in BLOCKS:
            run([b for b in BLOCKS if b != block], f"only-{block}")
    if which in ("all", "floor"):
        run(BLOCKS, "floor")


if __name__ == "__main__":
    main()
