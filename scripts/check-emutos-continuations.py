#!/usr/bin/env python3
"""The EmuTOS continuations gate: every `_cont` head is owned, every `run_` head is shared.

    scripts/check-emutos-continuations.py [project.json]

Reads the shipped EmuTOS reversible C project (the default path is
roms/emutos-1.4/etos256uk-reversec/project.json) and prints the continuation census of #622:

  * every `<owner>_cont` / `<owner>_cont_N` head (a run whose head is not a function entry,
    named after the function that branches into it) must be branched to from inside a function
    whose name is `<owner>` — the owner proof is the branch site in the project itself;
  * every `run_XXXXXXXX` head left must be branched to from more than one function (a shared
    tail, which has no single owner) — a run reached from one function only is an unnamed
    continuation and fails the gate.

Exit 0 when both hold, 1 otherwise.
"""
from __future__ import annotations

import bisect
import json
import re
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DEFAULT = ROOT / "roms" / "emutos-1.4" / "etos256uk-reversec" / "project.json"

HEAD = re.compile(
    r"^(?:void |u8 |u16 |u32 |s8 |s16 |s32 )?(\w+)\([^)]*\)[^\n]*@ 0x([0-9A-F]{8}) \{\s*$", re.M)
INSTRUCTION = re.compile(r"//\s*0x([0-9A-Fa-f]{8})\s")
GOTO = re.compile(r"goto(?:\.\w+)?\s+([A-Za-z_]\w*|[0-9A-Fa-f]{8})\b")


def main() -> int:
    path = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT
    statements = json.loads(path.read_text())["statements"]

    heads = [(m.group(1), int(m.group(2), 16), m.start(), m.end()) for m in HEAD.finditer(statements)]
    ranges = {}
    bodies = {}
    for index, (name, address, _, body_start) in enumerate(heads):
        body_end = heads[index + 1][2] if index + 1 < len(heads) else len(statements)
        body = statements[body_start:body_end]
        bodies[name] = body
        addresses = [int(a, 16) for a in INSTRUCTION.findall(body)]
        ranges[name] = (address, addresses[-1] if addresses else address)

    # every decoded instruction lies in exactly one run: the run's range is [head, last address]
    head_addresses = sorted((low, name) for name, (low, _) in ranges.items())
    lows = [low for low, _ in head_addresses]

    def run_at(target: int) -> str | None:
        index = bisect.bisect_right(lows, target) - 1
        if index < 0:
            return None
        name = head_addresses[index][1]
        return name if target <= ranges[name][1] else None

    def resolve(token: str) -> str | None:
        if token in ranges:
            return token
        match = re.fullmatch(r"(?:L_|run_)?([0-9A-Fa-f]{8})", token)
        return run_at(int(match.group(1), 16)) if match else None

    referrers = defaultdict(set)  # head name -> functions whose body branches into it
    for name, body in bodies.items():
        for token in GOTO.findall(body):
            destination = resolve(token)
            if destination and destination != name:
                referrers[destination].add(name)

    continuations = sorted(n for n in ranges if re.search(r"_cont(?:_\d+)?$", n))
    runs = sorted(n for n in ranges if n.startswith("run_"))
    failures = 0

    for name in continuations:
        owner = re.sub(r"_cont(?:_\d+)?$", "", name)
        # the owner proof is the branch site: directly from the owner, or from another
        # continuation of the same owner (a chain), never from another function
        callers = set()
        pending = list(referrers.get(name, set()))
        seen = set()
        while pending:
            caller = pending.pop()
            if caller in seen:
                continue
            seen.add(caller)
            if re.fullmatch(re.escape(owner) + r"_cont(?:_\d+)?", caller):
                pending.extend(referrers.get(caller, set()))
            else:
                callers.add(caller)
        if callers != {owner}:
            failures += 1
            print(f"FAIL  {name} @ 0x{ranges[name][0]:08X}: expected its owner {owner} alone, "
                  f"branched to from {sorted(callers) or 'nothing'}")
    print(f"  ok  {len(continuations)} continuation heads carry their owner's name "
          f"(a second continuation of one function is <owner>_cont_2) and are branched to from "
          f"inside that function alone")

    for name in runs:
        callers = sorted(referrers.get(name, set()))
        if len(callers) < 2:
            failures += 1
            print(f"FAIL  {name} @ 0x{ranges[name][0]:08X}: reached from {callers or 'nothing'} — "
                  f"one owner is a continuation and must be named <owner>_cont")
        else:
            print(f"       {name} @ 0x{ranges[name][0]:08X}: shared tail, reached from "
                  f"{', '.join(callers)}")
    print(f"  ok  {len(runs)} run_ heads left, each a shared tail reached from more than one function")

    print()
    print("continuations PASS" if failures == 0 else f"continuations FAIL — {failures} assertion(s)")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
