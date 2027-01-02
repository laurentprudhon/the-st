#!/usr/bin/env python3
"""ab-reference.py — alternating pairs of two harness builds on the #65 reference workload.

A host reading moves with the box's load (G8's own ticket #176), so a difference is decided by
alternating pairs, not by two runs: A B, then B A, then A B … The paired difference is the
protocol's datum (FINDINGS §22/§23); the median of the pair differences is what a report quotes.

Usage:  scripts/ab-reference.py HARNESS_A HARNESS_B [--pairs N] [--skip BLOCKS] [--frames N]
        [--window NAME:FROM:TO] [--out DIR]
"""

import argparse
import json
import os
import statistics
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)


def run(harness, out, frames, skip, window, tag):
    args = [sys.executable, os.path.join(HERE, "measure-reference.py"),
            "--harness", harness, "--out", out, "--frames", str(frames),
            "--skip", skip, "--window", window, "--tag", tag]
    proc = subprocess.run(args, cwd=ROOT, capture_output=True, text=True, check=True)
    return json.loads(proc.stdout)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("a")
    parser.add_argument("b")
    parser.add_argument("--pairs", type=int, default=3)
    parser.add_argument("--skip", default="")
    parser.add_argument("--frames", type=int, default=2400)
    parser.add_argument("--window", default="work:1400:2400")
    parser.add_argument("--out", default=os.path.join(ROOT, "runs", "65-abl", "ab"))
    args = parser.parse_args()

    rows = []
    for pair in range(args.pairs):
        order = ("a", "b") if pair % 2 == 0 else ("b", "a")
        got = {}
        for side in order:
            harness = args.a if side == "a" else args.b
            got[side] = run(harness, args.out, args.frames, args.skip, args.window,
                            f"p{pair + 1}-{side}")
        delta = float(got["b"]["window_mean_ms"]) - float(got["a"]["window_mean_ms"])
        rows.append((got["a"]["window_mean_ms"], got["b"]["window_mean_ms"], delta))
        print(f"pair {pair + 1} ({''.join(order).upper()}): A {got['a']['window_mean_ms']} ms  "
              f"B {got['b']['window_mean_ms']} ms  delta {delta:+.2f}  "
              f"instr {got['a']['instructions']} / {got['b']['instructions']}", flush=True)

    deltas = [r[2] for r in rows]
    print(f"median delta {statistics.median(deltas):+.2f} ms  "
          f"(spread {min(deltas):+.2f} .. {max(deltas):+.2f}, {len(deltas)} pairs)")


if __name__ == "__main__":
    main()
