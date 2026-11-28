#!/usr/bin/env python3
"""Draw the book's block diagrams from a table that lives in the chapter.

    book/tools/draw-blocks.py book/part-2/2.1-the-machine-as-components.md
    book/tools/draw-blocks.py --list book/part-2/2.1-the-machine-as-components.md

A diagram in this book is never hand-made and never drifts from its text: the blocks and the wires are
read out of two fenced tables in the chapter (`blocks` and `edges`), this script lays them out on a
grid, writes the SVG, and prints the table it drew. Move a wire in the prose, and the picture moves —
or the script fails, which is the point.

The chapter's `blocks` table names each block's id, title and detail; its `edges` table names the two
ends, the *group* the wire belongs to (the book's own grouping: bus, memory, video, sound, interrupt,
select, serial, grant, storage) and the wires it carries. **Layout is presentation, not a claim**, so
the grid cells live here, in `LAYOUT`, and a block that has no cell is an error rather than a guess.

Output goes beside the chapter in `figures/`, and the script writes the figure's provenance entry into
that directory's `MANIFEST.json` — a drawn figure declares its evidence and its script, exactly as a
fetched one declares its licence.

Needs no third-party library: the SVG is assembled as text.
"""
from __future__ import annotations

import hashlib
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

# The grid: column widths and row heights in SVG units, and the gap between cells.
COLUMNS = [190, 292, 226, 214]
ROWS = [126, 120, 120, 112, 112]
GAP = 130
MARGIN = 34

# Block id -> (column, row, rowspan). Presentation only; the blocks themselves come from the chapter.
LAYOUT = {
    "cpu": (0, 0, 1),
    "blitter": (0, 1, 1),
    "scu": (1, 0, 3),
    "ram": (1, 3, 1),
    "rom": (0, 2, 1),
    "shifter": (2, 0, 1),
    "psg": (2, 1, 1),
    "mfp": (2, 2, 1),
    "acias": (2, 3, 1),
    "fdc": (2, 4, 1),
    "videoout": (3, 0, 1),
    "dacmix": (3, 1, 1),
    "inputs": (3, 2, 2),
    "disks": (3, 4, 1),
}

GROUPS = {
    "bus": ("#1f4e79", "the CPU bus"),
    "memory": ("#2e7d6f", "the memory interface"),
    "video": ("#6a3d9a", "the display fetch"),
    "sound": ("#2f7d32", "the sound path"),
    "interrupt": ("#b3261e", "interrupts"),
    "select": ("#6b6b6b", "address decode"),
    "input": ("#b35c00", "input links"),
    "grant": ("#a0306f", "bus ownership"),
    "storage": ("#8a5a00", "the disk path"),
}

FONT = "'DejaVu Sans', 'Helvetica Neue', Helvetica, Arial, sans-serif"


def cell(block: str) -> tuple[float, float, float, float]:
    """(x, y, w, h) of a block's cell, from the grid and its span."""
    col, row, span = LAYOUT[block]
    x = MARGIN + sum(COLUMNS[:col]) + GAP * col
    y = MARGIN + sum(ROWS[:row]) + GAP * row
    w = COLUMNS[col]
    h = sum(ROWS[row:row + span]) + GAP * (span - 1)
    return x, y, w, h


def read_tables(chapter: Path) -> tuple[list[dict], list[dict]]:
    """The `blocks` and `edges` fenced tables, as lists of dicts."""
    text = chapter.read_text()
    out = {}
    for name in ("blocks", "edges"):
        m = re.search(rf"^```{name}\n(.*?)^```", text, re.S | re.M)
        if not m:
            raise SystemExit(f"{chapter}: no ```{name} table")
        rows = []
        header = None
        for line in m.group(1).splitlines():
            line = line.strip()
            if not line.startswith("|"):
                continue
            cells = [c.strip() for c in line.strip("|").split("|")]
            if header is None:
                header = cells
                continue
            if set("".join(cells)) <= set("-: "):
                continue
            rows.append(dict(zip(header, cells)))
        out[name] = rows
    return out["blocks"], out["edges"]


def esc(s: str) -> str:
    return (s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;"))


def wrap(text: str, width: int) -> list[str]:
    words, lines, cur = text.split(), [], ""
    for w in words:
        if cur and len(cur) + 1 + len(w) > width:
            lines.append(cur)
            cur = w
        else:
            cur = f"{cur} {w}".strip()
    if cur:
        lines.append(cur)
    return lines


def side_point(box, side, offset=0):
    x, y, w, h = box
    return {
        "left": (x, y + h / 2 + offset),
        "right": (x + w, y + h / 2 + offset),
        "top": (x + w / 2 + offset, y),
        "bottom": (x + w / 2 + offset, y + h),
    }[side]


def route(p1, p2, corridor=None) -> list[tuple[float, float]]:
    """Orthogonal polyline: one bend between two horizontal or two vertical runs."""
    (x1, y1), (x2, y2) = p1, p2
    if abs(x1 - x2) < 2 or abs(y1 - y2) < 2:
        return [p1, p2]
    if corridor is not None:
        return [p1, (corridor, y1), (corridor, y2), p2]
    # bend in the middle of the gap, never flush against either box
    return [p1, ((x1 + x2) / 2, y1), ((x1 + x2) / 2, y2), p2]


def ends(box_a, box_b):
    """(point, side) on each box, choosing the axis the two boxes are furthest apart on."""
    ax, ay, aw, ah = box_a
    bx, by, bw, bh = box_b
    if abs(bx - ax) > abs(by - ay):
        if bx > ax:
            return side_point(box_a, "right"), side_point(box_b, "left")
        return side_point(box_a, "left"), side_point(box_b, "right")
    if by > ay:
        return side_point(box_a, "bottom"), side_point(box_b, "top")
    return side_point(box_a, "top"), side_point(box_b, "bottom")


def build_svg(blocks, edges):
    boxes = {b["id"]: cell(b["id"]) for b in blocks}
    missing = [b["id"] for b in blocks if b["id"] not in LAYOUT]
    if missing:
        raise SystemExit(f"no layout cell for: {', '.join(missing)}")
    width = MARGIN * 2 + sum(COLUMNS) + GAP * (len(COLUMNS) - 1)
    height = MARGIN * 2 + sum(ROWS) + GAP * (len(ROWS) - 1)
    # two wires between the same pair of blocks would be drawn on top of each other: give each a lane
    pairs: dict[frozenset, list[int]] = {}
    for i, e in enumerate(edges):
        pairs.setdefault(frozenset((e["from"], e["to"])), []).append(i)
    lane = {}
    for ids in pairs.values():
        for k, i in enumerate(ids):
            lane[i] = (k - (len(ids) - 1) / 2) * 13
    out = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
        f'viewBox="0 0 {width} {height}" font-family="{FONT}">',
        f'<rect width="{width}" height="{height}" fill="#ffffff"/>',
    ]
    for name, (colour, _) in GROUPS.items():
        out.append(
            f'<marker id="a-{name}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" '
            f'markerHeight="7" orient="auto-start-reverse">'
            f'<path d="M0,0 L10,5 L0,10 z" fill="{colour}"/></marker>')
    labels: list[str] = []
    label_rects: list[tuple] = []
    segments: list[tuple] = []
    legend_rect = None
    # wires first, so the blocks sit on top of their ends
    for i, e in enumerate(edges):
        colour = GROUPS[e["group"]][0]
        a, b = e["from"], e["to"]
        corridor = None
        if boxes[a][0] == boxes[b][0] and boxes[a][2] == boxes[b][2]:
            corridor = boxes[a][0] + boxes[a][2] / 2
        p1, p2 = ends(boxes[a], boxes[b])
        off = lane.get(i, 0)
        if abs(p1[0] - p2[0]) < 2:                      # vertical run: shift in x
            p1, p2 = (p1[0] + off, p1[1]), (p2[0] + off, p2[1])
            corridor = None if corridor is None else corridor + off
        else:                                           # horizontal run: shift in y
            p1, p2 = (p1[0], p1[1] + off), (p2[0], p2[1] + off)
        pts = route(p1, p2, corridor)
        d = " ".join(f"{'M' if i2 == 0 else 'L'}{x:.1f},{y:.1f}" for i2, (x, y) in enumerate(pts))
        out.append(f'<path d="{d}" fill="none" stroke="{colour}" stroke-width="1.8" '
                   f'marker-end="url(#a-{e["group"]})" stroke-linejoin="round"/>')
        # the label sits at the middle of the wire — always in a gap between cells — and is nudged
        # off the wire when two wires share a pair of blocks, so the two labels cannot collide
        mx, my = (p1[0] + p2[0]) / 2, (p1[1] + p2[1]) / 2
        nud = lane.get(i, 0) * 1.9
        if abs(p1[0] - p2[0]) < 2:
            mx += nud
        else:
            my += nud
        lines = wrap(e.get("label") or e["wires"], 17)
        wmax = max(len(l) for l in lines) * 5.9 + 10
        left = min(max(mx - wmax / 2, 3), width - wmax - 3)
        top = my - (len(lines) * 12.5) / 2 - 1
        segments.append((a, b, pts))
        label_rects.append((left, top, wmax, len(lines) * 12.5 + 2, " ".join(lines)))
        labels.append(f'<rect x="{left:.1f}" y="{top:.1f}" width="{wmax:.1f}" '
                      f'height="{len(lines) * 12.5 + 2:.1f}" fill="#ffffff" stroke="none"/>')
        for k, line in enumerate(lines):
            labels.append(f'<text x="{left + wmax / 2:.1f}" y="{top + 11 + k * 12.5:.1f}" '
                          f'fill="{colour}" font-size="10.5" text-anchor="middle">{esc(line)}</text>')
    for b in blocks:
        x, y, w, h = boxes[b["id"]]
        out.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="7" fill="#f6f7f9" '
                   f'stroke="#333333" stroke-width="1.4"/>')
        title = wrap(b["title"], max(8, int(w / 7.6)))
        for k, line in enumerate(title):
            out.append(f'<text x="{x + 12}" y="{y + 24 + k * 17}" fill="#111111" font-size="14.5" '
                       f'font-weight="600">{esc(line)}</text>')
        base = y + 24 + len(title) * 17 + 4
        for i, line in enumerate(wrap(b["detail"], int(w / 6.4))):
            out.append(f'<text x="{x + 12}" y="{base + i * 13.5}" fill="#404040" '
                       f'font-size="10.8">{esc(line)}</text>')
    out.extend(labels)          # labels last, so no box can cover one
    # legend, in the empty cells under the CPU
    lx = cell("blitter")[0]
    ly = MARGIN + sum(ROWS[:3]) + GAP * 3
    legend_rect = (lx, ly, COLUMNS[0], ROWS[3] + GAP + ROWS[4])
    out.append(f'<rect x="{lx}" y="{ly}" width="{COLUMNS[0]}" height="{ROWS[3] + GAP + ROWS[4]}" '
               f'rx="7" fill="#fbfbfc" stroke="#d0d0d0" stroke-width="1"/>')
    out.append(f'<text x="{lx + 12}" y="{ly + 22}" fill="#111111" font-size="11.5" '
               f'font-weight="600">the wires, by what they are for</text>')
    for i, (name, (colour, label)) in enumerate(GROUPS.items()):
        yy = ly + 40 + i * 15.4
        out.append(f'<line x1="{lx + 12}" y1="{yy - 3}" x2="{lx + 34}" y2="{yy - 3}" '
                   f'stroke="{colour}" stroke-width="2"/>')
        out.append(f'<text x="{lx + 40}" y="{yy}" fill="#303030" font-size="10.2">{esc(label)}</text>')
    out.append("</svg>")
    return "\n".join(out) + "\n", width, height, boxes, label_rects, segments, legend_rect


def manifest_entry(chapter: Path, figure: Path, blocks, edges, note: str,
                   width: int, height: int) -> dict:
    return {
        "file": figure.name,
        "chapter": chapter.relative_to(ROOT).as_posix(),
        "note": note,
        "drawn_by": "book/tools/draw-blocks.py",
        "evidence": "derived: the chapter's own block and edge tables",
        "blocks": len(blocks),
        "edges": len(edges),
        "groups": sorted({e["group"] for e in edges}),
        "width": width,
        "height": height,
        "bytes": figure.stat().st_size,
        "sha256": hashlib.sha256(figure.read_bytes()).hexdigest(),
    }


def rects_hit(a, b, pad=0.0) -> bool:
    ax, ay, aw, ah = a
    bx, by, bw, bh = b
    return not (ax + aw <= bx + pad or bx + bw <= ax + pad or
                ay + ah <= by + pad or by + bh <= ay + pad)


def audit(blocks, edges, width, height, boxes, label_rects, segments, legend) -> list[str]:
    """Geometry the eye would call a defect, found by arithmetic instead.

    A generated diagram can be wrong in ways a reader sees at once and a script does not: a label
    printed across a box border, a wire crossing a box it does not belong to, the legend sitting on a
    block. These are cheap to test, so they are tested — and a failure stops the script.
    """
    problems = []
    for (lx, ly, lw, lh, text) in label_rects:
        for bid, box in boxes.items():
            if rects_hit((lx, ly, lw, lh), box, pad=-2):
                problems.append(f"label `{text}` overlaps block `{bid}`")
        if lx < 0 or ly < 0 or lx + lw > width or ly + lh > height:
            problems.append(f"label `{text}` falls outside the frame")
    for (a, b, pts) in segments:
        for (p1, p2) in zip(pts, pts[1:]):
            seg = (min(p1[0], p2[0]), min(p1[1], p2[1]),
                   abs(p1[0] - p2[0]) + 1.5, abs(p1[1] - p2[1]) + 1.5)
            for bid, box in boxes.items():
                if bid in (a, b):
                    continue
                if rects_hit(seg, box, pad=-1):
                    problems.append(f"wire {a}->{b} crosses block `{bid}`")
    if legend:
        for bid, box in boxes.items():
            if rects_hit(legend, box, pad=-1):
                problems.append(f"the legend overlaps block `{bid}`")
    for i in range(len(label_rects)):
        for j in range(i + 1, len(label_rects)):
            if rects_hit(label_rects[i][:4], label_rects[j][:4], pad=-1):
                problems.append(f"labels `{label_rects[i][4]}` and `{label_rects[j][4]}` overlap")
    return problems


def main() -> int:
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        raise SystemExit(__doc__)
    chapter = Path(args[0]).resolve()
    blocks, edges = read_tables(chapter)
    if "--list" in sys.argv:
        for b in blocks:
            print(f"block {b['id']:<10} {b['title']}: {b['detail']}")
        for e in edges:
            print(f"edge  {e['from']:<10} -> {e['to']:<10} [{e['group']}] {e['wires']}")
        return 0
    svg, width, height, boxes, label_rects, segments, legend_rect = build_svg(blocks, edges)
    problems = audit(blocks, edges, width, height, boxes, label_rects, segments, legend_rect)
    target = chapter.parent / "figures" / f"{chapter.stem}.svg"
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(svg)
    print(f"drew {target.relative_to(ROOT)}  ({width}×{height}, {len(blocks)} blocks, {len(edges)} wires)")
    for b in blocks:
        print(f"  block {b['id']:<10} {b['title']}")
    for e in edges:
        print(f"  wire  {e['from']:<10} -> {e['to']:<10} {e['group']:<10} {e['wires']}")
    for p in problems:
        print(f"  GEOMETRY {p}")
    if problems:
        print(f"the figure has {len(problems)} geometry defect(s); fix the tables or the layout")
        return 1
    mpath = target.parent / "MANIFEST.json"
    entries = json.loads(mpath.read_text()) if mpath.exists() else []
    note = next((b["detail"] for b in blocks if b["id"] == "scu"), "")
    entries = [e for e in entries if e.get("file") != target.name]
    entries.append(manifest_entry(chapter, target, blocks, edges, note, width, height))
    mpath.write_text(json.dumps(entries, indent=2, ensure_ascii=False) + "\n")
    print(f"  entry  {mpath.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
