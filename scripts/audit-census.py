#!/usr/bin/env python3
"""The phase's audit census, from the audits themselves.

    scripts/audit-census.py                 # the census, as JSON on stdout
    scripts/audit-census.py --table         # the same, as the markdown table the audit file carries
    scripts/audit-census.py --write         # rewrite that table in docs/handoffs/documentation-audit.md
    scripts/audit-census.py --check         # fail when the audit file and a fresh census disagree

Why a script: `docs/handoffs/documentation-audit.md` restates 48 dated audits, and a count typed
from a scan is wrong by a dozen (the phase has already paid for that once, with a chapter map).
The audits are not one shape — 35 record every row with its verdict, 13 record their `found`
rows as a numbered prose list — so this reads both and prints, per file, the rows it could count
and the total it could not.

The verdict vocabulary is the phase's five, and a reader's own word is mapped onto them:
`wrong`/`wrong (cell)` → `wrong source`, `partial` → `overstated`; anything else keeps its label.

A `not found` row is *resolved* when its own cell or note says so (`→ fixed`, `→ cut`,
`relabelled`, `reworded`), or when its row number is named in the file's "What this audit
changed" section. Anything else is an `unresolved` row and the audit file prints it by number —
the phase's rule is that this count is zero.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BOOK = ROOT / "book"
AUDIT = BOOK / ".audit"
REPORT = ROOT / "docs/handoffs/documentation-audit.md"
BEGIN, END = "<!-- census:begin -->", "<!-- census:end -->"

VERDICTS = ("found", "overstated", "wrong source", "not found", "cut")
RESOLVED = ("fixed", "cut", "removed", "relabelled", "reworded", "rewritten", "re-sourced")
FOUND_LIST = re.compile(r"Rows?\s+`?found`?\s*\n+\s*([\d,\s–—-]+)", re.I)
CHANGED = re.compile(r"^##\s+(?:What this audit changed|What changed|What was done|Sweep — )", re.M)
FOUND_COUNT = re.compile(r"(\d+)\s+`?found`?", re.I)

# Six audits whose unit count cannot be counted off their table, reconciled by hand against their own header.
# Each value is what the audit says, and the note is why the table alone does not give it.
OVERRIDES = {
    "part-4/4.8-the-code.md": (23, "header: 23 rows, 17 `found` — the `found` rows are not listed"),
    "part-5/5.5-bus-cycles-and-signals.md": (38, "table lists 21 non-`found` rows; the header's '34' predates the last four"),
    "part-5/5.6-timing-diagrams.md": (33, "table lists 18 non-`found` rows; the header claims 24 and does not record six"),
    "part-5/5.7-cycle-counting.md": (34, "table lists 12 non-`found` rows; the header says 14"),
    "appendix/B-the-unknowns.md": (7, "seven prose paragraphs, numbered 20–26 across the appendices"),
    "appendix/D-sources.md": (5, "five prose paragraphs, numbered 27–31 across the appendices"),
}


def norm(cell: str) -> str | None:
    s = cell.strip().strip("*`_ ").lower()
    if s.startswith("found"):
        return "found"
    if s.startswith("overstated") or s.startswith("partial"):
        return "overstated"
    if s.startswith("wrong"):
        return "wrong source"
    if s.startswith("not found"):
        return "not found"
    if s.startswith("cut"):
        return "cut"
    return None


def cells(line: str) -> list[str]:
    body = line.strip().strip("|")
    out, cur, i = [], "", 0
    while i < len(body):
        ch = body[i]
        if ch == "\\" and i + 1 < len(body) and body[i + 1] == "|":
            cur += "|"
            i += 2
            continue
        if ch == "|":
            out.append(cur.strip())
            cur = ""
            i += 1
            continue
        cur += ch
        i += 1
    out.append(cur.strip())
    return out


def ranges(text: str) -> set[int]:
    """`1–6, 8–12, 30` → {1..6, 8..12, 30}. En dashes and hyphens alike."""
    out: set[int] = set()
    for a, b in re.findall(r"(\d+)\s*[–—-]\s*(\d+)", text):
        if int(a) <= int(b) <= int(a) + 500:
            out |= set(range(int(a), int(b) + 1))
    for n in re.findall(r"(?<![–—\d-])(\d+)(?![–—\d-])", re.sub(r"\d+\s*[–—-]\s*\d+", "", text)):
        out.add(int(n))
    return out


def census_one(path: Path) -> dict:
    text = path.read_text()
    m = CHANGED.search(text)
    changed = text[m.start():].lower() if m else ""
    body = text[: m.start()] if m else text

    rows, counts = 0, Counter()
    unresolved: list[str] = []
    for line in body.splitlines():
        if not line.strip().startswith("|"):
            continue
        c = cells(line)
        if len(c) < 3 or not re.fullmatch(r"\d+", c[0] or ""):
            continue
        verdict, at = None, None
        for i, cell in enumerate(c[1:], 1):
            verdict = norm(cell)
            if verdict:
                at = i
                break
        if not verdict:
            continue
        rows += 1
        counts[verdict] += 1
        if verdict == "not found":
            whole = " ".join(c).lower()
            n = c[0]
            ok = any(k in whole for k in RESOLVED)
            if not ok:
                ok = bool(re.search(rf"#\s*{n}\b|\brow\s*{n}\b", changed))
            if not ok:
                ok = bool(re.search(rf"(?m)^\s*[-*\d.]*\s*{n}\s*[—–.\-]", changed))
            if not ok:
                unresolved.append(n)

    numbered = {int(c[0]) for c in (cells(l) for l in body.splitlines() if l.strip().startswith("|"))
                if len(c) >= 3 and re.fullmatch(r"\d+", c[0] or "")}
    fl = FOUND_LIST.search(body)
    found_listed = ranges(fl.group(1)) if fl else set()
    if found_listed:
        seen = numbered | found_listed
        top = max(seen) if seen else 0
        holes = [n for n in range(1, top + 1) if n not in seen]
    elif counts["found"] == 0:
        # A table of non-`found` rows only: the file states how many were clean.
        stated = FOUND_COUNT.search(text)
        top = (int(stated.group(1)) if stated else 0) + rows
        holes = []
    else:
        top = max(numbered) if numbered else 0
        holes = [n for n in range(1, top + 1) if n not in numbered]

    key = str(path.relative_to(AUDIT))
    if key in OVERRIDES:
        top = OVERRIDES[key][0]
    # Every unit the audit read carries one verdict, so `found` is what the others leave.
    other = counts["overstated"] + counts["wrong source"] + counts["not found"] + counts["cut"]
    counts["found"] = max(0, top - other) if top else counts["found"]

    return {
        "file": str(path.relative_to(AUDIT)),
        "rows": rows,
        "found_listed": len(found_listed),
        "total": top,
        "holes": holes,
        "counts": {v: counts.get(v, 0) for v in VERDICTS},
        "unresolved_not_found": unresolved,
    }


def census() -> list[dict]:
    files = sorted(p for p in AUDIT.rglob("*.md") if p.name != "README.md")
    assert files, "no audits under book/.audit"
    return [census_one(p) for p in files]


def slug(f: str) -> str:
    return f[:-3] if f.endswith(".md") else f


def table(rows: list[dict]) -> str:
    out = ["| file | units | found | overstated | wrong source | `not found` | cut | unmarked |",
           "|---|---|---|---|---|---|---|---|"]
    tot = Counter()
    for r in rows:
        c = r["counts"]
        for k, v in c.items():
            tot[k] += v
        tot["units"] += r["total"]
        flag = f" **{', '.join(r['unresolved_not_found'])}**" if r["unresolved_not_found"] else "0"
        out.append(f"| `{slug(r['file'])}` | {r['total']} | {c['found']} | {c['overstated']} | "
                   f"{c['wrong source']} | {c['not found']} | {c['cut']} | {flag} |")
    out.append(f"| **48 files** | **{tot['units']}** | **{tot['found']}** | **{tot['overstated']}** | "
               f"**{tot['wrong source']}** | **{tot['not found']}** | **{tot['cut']}** | "
               f"**{sum(len(r['unresolved_not_found']) for r in rows)}** |")
    out.append("")
    out.append("`unmarked` counts `not found` rows that carry no `→ fixed`/action marker of their own; each is "
               "reconciled by number in §3, and the phase's rule is that the resolved count is zero.")
    out.append("")
    gaps = [r for r in rows if r["file"] in OVERRIDES]
    if gaps:
        out.append("Six audits the table alone cannot count, reconciled against their own header: "
                   + "; ".join(f"`{slug(r['file'])}` {r['total']} — {OVERRIDES[r['file']][1]}" for r in gaps) + ".")
    gaps = [r for r in rows if r["holes"]]
    if gaps:
        out.append("Gaps in the numbering (a unit the audit counted but did not record): "
                   + "; ".join(f"`{slug(r['file'])}` {', '.join(map(str, r['holes'][:6]))}"
                               + ("…" if len(r["holes"]) > 6 else "") for r in gaps) + ".")
    return "\n".join(out)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--table", action="store_true")
    ap.add_argument("--write", action="store_true")
    ap.add_argument("--check", action="store_true")
    a = ap.parse_args()

    rows = census()
    if a.write or a.check:
        if not REPORT.exists():
            print(f"{REPORT.relative_to(ROOT)} does not exist yet")
            return 2
        text = REPORT.read_text()
        assert BEGIN in text and END in text, "documentation-audit.md has no census block"
        head, rest = text.split(BEGIN, 1)
        _, tail = rest.split(END, 1)
        fresh = f"{BEGIN}\n\n{table(rows)}\n\n{END}"
        have = text
        want = f"{head}{fresh}{tail}"
        if a.check:
            if have != want:
                print("documentation-audit.md's census table is stale — run scripts/audit-census.py --write")
                return 1
            print(f"census current: {len(rows)} files, {sum(r['total'] for r in rows)} units")
            return 0
        REPORT.write_text(want)
        print(f"census written: {len(rows)} files, {sum(r['total'] for r in rows)} units")
        return 0

    if a.table:
        print(table(rows))
        return 0

    print(json.dumps({
        "files": len(rows),
        "units": sum(r["total"] for r in rows),
        "counts": {v: sum(r["counts"][v] for r in rows) for v in VERDICTS},
        "unresolved": {r["file"]: r["unresolved_not_found"] for r in rows if r["unresolved_not_found"]},
        "rows": rows,
    }, indent=1))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
