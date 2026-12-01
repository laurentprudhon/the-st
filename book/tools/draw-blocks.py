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
the grid cells live here, in `GEOMETRY`, and a block that has no cell is an error rather than a guess. A
chapter that wants a chain of stages instead of a map of groups carries a ```layout fence naming
`sequence`; its cells are the chain's, in order, and the script prints which layout it used.

A chapter may carry **more than one figure**: the script reads every fenced table in the file, pairs the
nth `blocks` fence with the nth `edges` fence, and takes the nth bare-word `layout` fence for the pair.
An `edges` fence with no rows is legal and draws no wires — that is what a plate does (`chips`: one box
per chip, its members in `detail`), where a map does not (`mapping`: the board's parts in one column and
the model's chips in the other, a wire per membership, so a part split between two chips carries two and
three parts merged into one chip converge).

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

# The grids. A chapter picks one with a fenced ```layout table whose single cell is its name; the
# default is `groups`. **Layout is presentation, not a claim**, but a block with no cell in the chosen
# grid is an error rather than a guess, exactly as before.
#
#   groups   — the machine as functional groups, one box per part (2.1's figure)
#   mapping  — two columns: the board's parts on the left, the model's chips on the right, one wire per
#              membership; a `span` taller cell is how three parts merge into one chip (4.1's figure 1)
#   chips    — one box per chip with its members in `detail`, and no wires: the plate a reader consults
#              (4.1's figure 2). vgap is separate from gap on both, and the height uses it.
#   sequence — a chain of stages read top to bottom: one column, one row per stage, one wire between
#              consecutive rows (2.9's figure). A stage that is fed by something not on the chain says
#              so in its own `detail`; a side box would need an edge that crosses the spine.
GEOMETRY = {
    "groups": {
        "columns": [190, 292, 226, 214],
        "rows": [126, 120, 120, 112, 112],
        "gap": 130,
        "margin": 34,
        "legend": True,
        "cells": {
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
        },
    },
    "mapping": {
        # a physical part and the virtual chips it becomes: one column each side, one wire per
        # membership, so a part that is cut in half carries two wires and two parts that are merged
        # carry one each into the same box (4.1's figure)
        "columns": [336, 336],
        "rows": [76, 76, 76, 76, 76, 76, 76, 76, 76, 76],
        "gap": 190,
        "vgap": 12,
        "margin": 34,
        "legend": False,
        "cells": {
            "u100": (0, 0, 1), "u400": (0, 1, 1), "u401": (0, 2, 1), "u202": (0, 3, 1),
            "u508": (0, 4, 1), "u300": (0, 5, 1), "u301": (0, 6, 1), "u203": (0, 7, 1),
            "u101": (0, 8, 1), "u201": (0, 9, 1),
            "cpu": (1, 0, 1), "scu": (1, 1, 1), "video": (1, 2, 1), "sound": (1, 3, 2),
            "disk": (1, 5, 2), "timers": (1, 7, 1), "blitter": (1, 8, 1),
            "controllers": (1, 9, 1),
        },
    },
    "chips": {
        # the eight chips as a plate, no wires: what each one is regrouped from (4.1's second figure)
        "columns": [270, 270, 270, 270],
        "rows": [168, 168],
        "gap": 30,
        "vgap": 24,
        "margin": 34,
        "legend": False,
        "cells": {
            "cpu": (0, 0, 1), "scu": (1, 0, 1), "video": (2, 0, 1), "sound": (3, 0, 1),
            "disk": (0, 1, 1), "timers": (1, 1, 1), "controllers": (2, 1, 1), "blitter": (3, 1, 1),
        },
    },
    "sequence": {
        "columns": [452],
        "rows": [78, 78, 78, 78, 78, 78, 78],
        "gap": 92,
        "margin": 34,
        "legend": False,
        "cells": {
            "sources": (0, 0, 1),
            "selector": (0, 1, 1),
            "irq": (0, 2, 1),
            "arbitration": (0, 3, 1),
            "ipl": (0, 4, 1),
            "ack": (0, 5, 1),
            "vector": (0, 6, 1),
            # 5.3's control path: the word, the two stores, the bank, the unit
            "ird": (0, 0, 1),
            "sequence": (0, 1, 1),
            "datapath": (0, 2, 1),
            "bank": (0, 3, 1),
            "eu": (0, 4, 1),
            # 5.4's entry order: the six writes an exception makes
            "sr_copy": (0, 0, 1),
            "pcl": (0, 1, 1),
            "iack": (0, 2, 1),
            "sr_write": (0, 3, 1),
            "pch": (0, 4, 1),
            "vector_read": (0, 5, 1),
            # 6.6's descent: one Fread from the trap to the controller's data register
            "ftrap": (0, 0, 1),
            "fenter": (0, 1, 1),
            "fosif": (0, 2, 1),
            "fsft": (0, 3, 1),
            "fbcb": (0, 4, 1),
            "fblk": (0, 5, 1),
            "ffdc": (0, 6, 1),
        },
    },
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


def cell(block: str, geom: dict) -> tuple[float, float, float, float]:
    """(x, y, w, h) of a block's cell, from the chosen grid and its span."""
    if block not in geom["cells"]:
        raise SystemExit(f"no layout cell for: {block} (layout {geom['name']})")
    col, row, span = geom["cells"][block]
    columns, rows = geom["columns"], geom["rows"]
    gap, margin = geom["gap"], geom["margin"]
    vgap = geom.get("vgap", gap)
    x = margin + sum(columns[:col]) + gap * col
    y = margin + sum(rows[:row]) + vgap * row
    w = columns[col]
    h = sum(rows[row:row + span]) + vgap * (span - 1)
    return x, y, w, h


def read_fences(chapter: Path, name: str) -> list[list[dict]]:
    """Every ```name table in the chapter, in reading order (a chapter may carry several figures)."""
    text = chapter.read_text()
    out = []
    for m in re.finditer(rf"^```{name}\n(.*?)^```", text, re.S | re.M):
        rows, header = [], None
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
        out.append(rows)
    return out


def read_layout_names(chapter: Path) -> list[str]:
    """The ```layout fences' words, in order. A fence is a bare word (`sequence`) or a one-cell table."""
    out = []
    for m in re.finditer(r"^```layout\n(.*?)^```", chapter.read_text(), re.S | re.M):
        words = [w for w in re.split(r"[|\s]+", m.group(1))
                 if w and set(w) - set("-:.")]
        if not words:
            continue
        out.append(next((w for w in words if w in GEOMETRY), words[0]))
    return out


def read_figures(chapter: Path) -> list[dict]:
    """The chapter's figures, in order: the nth blocks fence pairs with the nth edges fence.

    One figure keeps the old naming (`<stem>.svg`, layout `groups` unless a ```layout fence says
    otherwise, so 2.1 and 2.4 regenerate byte-identically); a second figure is `<stem>-2.svg`, a third
    `<stem>-3.svg`, and each takes its own ```layout and ```figure fence by position.
    """
    blocks = read_fences(chapter, "blocks")
    edges = read_fences(chapter, "edges")
    if not blocks:
        raise SystemExit(f"{chapter}: no ```blocks table")
    if len(blocks) != len(edges):
        raise SystemExit(f"{chapter}: {len(blocks)} ```blocks fences but {len(edges)} ```edges fences")
    layouts = read_layout_names(chapter)
    captions = read_fences(chapter, "figure")
    figures = []
    for i in range(len(blocks)):
        name = "groups"
        if i < len(layouts) and layouts[i]:
            name = layouts[i]
        if name not in GEOMETRY:
            raise SystemExit(f"{chapter}: figure {i + 1}: unknown layout `{name}` "
                             f"(have: {', '.join(GEOMETRY)})")
        note = ""
        if i < len(captions) and captions[i]:
            note = (captions[i][0].get("note") or "").strip()
        figures.append(dict(blocks=blocks[i], edges=edges[i], layout=name, note=note))
    return figures


def target_for(chapter: Path, index: int) -> Path:
    stem = chapter.stem if index == 0 else f"{chapter.stem}-{index + 1}"
    return chapter.parent / "figures" / f"{stem}.svg"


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


def build_svg(blocks, edges, geom):
    boxes = {b["id"]: cell(b["id"], geom) for b in blocks}
    width = geom["margin"] * 2 + sum(geom["columns"]) + geom["gap"] * (len(geom["columns"]) - 1)
    vgap = geom.get("vgap", geom["gap"])
    height = geom["margin"] * 2 + sum(geom["rows"]) + vgap * (len(geom["rows"]) - 1)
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
    if not geom["legend"]:
        return "\n".join(out + ["</svg>"]) + "\n", width, height, boxes, label_rects, segments, None
    # legend, in the empty cells under the CPU
    lx = cell("blitter", geom)[0]
    ly = geom["margin"] + sum(geom["rows"][:3]) + geom["gap"] * 3
    legend_rect = (lx, ly, geom["columns"][0], geom["rows"][3] + geom["gap"] + geom["rows"][4])
    out.append(f'<rect x="{lx}" y="{ly}" width="{geom["columns"][0]}" '
               f'height="{geom["rows"][3] + geom["gap"] + geom["rows"][4]}" '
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


def read_bands(chapter: Path) -> list[dict]:
    """The `bands` fenced table of an address-space chapter: start, end, what, kind."""
    text = chapter.read_text()
    m = re.search(r"^```bands\n(.*?)^```", text, re.S | re.M)
    if not m:
        raise SystemExit(f"{chapter}: no ```bands table")
    rows, header = [], None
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
    return rows


BAND_COLOURS = {
    "ram": ("#2e7d6f", "#ffffff"),
    "fault": ("#e6e6e6", "#444444"),
    "rom": ("#1f4e79", "#ffffff"),
    "cartridge": ("#8a5a00", "#ffffff"),
    "io": ("#6a3d9a", "#ffffff"),
    # a band chart that is not an address space (6.5's slot map): the same bar, the same arithmetic
    "input": ("#3c6e9f", "#ffffff"),
    "screen": ("#8a5a00", "#ffffff"),
    "storage": ("#2e7d6f", "#ffffff"),
    "sound": ("#6a3d9a", "#ffffff"),
    "system": ("#5f5f5f", "#ffffff"),
    "hole": ("#e6e6e6", "#444444"),
}


def read_band_figure(chapter: Path) -> dict:
    """An optional `figure` fence over a `bands` table: `title`, and `ruler` (a hex step) if the space is not the
    address space. A band chart of something else — 6.5's slot map — must not be labelled "the 24-bit address
    space", and its ruler must count slots, not megabytes."""
    fig = {"title": "the 24-bit address space, to scale", "ruler": None, "_fenced": False}
    m = re.search(r"^```figure\n(.*?)^```", chapter.read_text(), re.S | re.M)
    if not m:
        return fig
    fig["_fenced"] = True
    for row in m.group(1).splitlines():
        if not row.strip().startswith("|"):
            continue
        cells = [c.strip() for c in row.strip().strip("|").split("|")]
        if len(cells) >= 2 and cells[0] in fig and cells[1]:
            fig[cells[0]] = cells[1]
    return fig


def build_bands(chapter: Path, bands: list[dict], fig: dict | None = None) -> tuple[str, int, int]:
    """A proportional bar over a band table: the point is how much of the space each band is."""
    fig = fig or {"title": "the 24-bit address space, to scale", "ruler": None}
    size = max(int(b["end"], 16) for b in bands) + 1
    top, left, bar_w, height = 54, 150, 168, 620
    width = 760
    scale = height / size
    out = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height + top + 40}" '
        f'viewBox="0 0 {width} {height + top + 40}" font-family="{FONT}">',
        f'<rect width="{width}" height="{height + top + 40}" fill="#ffffff"/>',
        f'<text x="{left}" y="30" fill="#111111" font-size="14.5" font-weight="600">'
        f'{esc(fig["title"])}</text>',
    ]
    labels = []
    last_y = -1e9
    for b in bands:
        start, end = int(b["start"], 16), int(b["end"], 16)
        fill, ink = BAND_COLOURS.get(b["kind"], ("#cccccc", "#111111"))
        y = top + start * scale
        h = max(2.2, (end - start + 1) * scale)
        out.append(f'<rect x="{left}" y="{y:.1f}" width="{bar_w}" height="{h:.1f}" '
                   f'fill="{fill}" stroke="#333333" stroke-width="0.7"/>')
        # labels go to the right of the bar; thin bands stack them, so they are pushed apart
        cy = y + h / 2
        ly = max(cy, last_y + 46)
        last_y = ly
        labels.append((cy, ly, b))
    for cy, ly, b in labels:
        out.append(f'<line x1="{left + bar_w}" y1="{cy:.1f}" x2="{left + bar_w + 26}" y2="{ly:.1f}" '
                   f'stroke="#555555" stroke-width="0.8"/>')
        out.append(f'<text x="{left + bar_w + 32}" y="{ly + 4:.1f}" fill="#111111" font-size="11.5">'
                   f'{esc(b["what"])}</text>')
        out.append(f'<text x="{left + bar_w + 32}" y="{ly + 18:.1f}" fill="#555555" font-size="10">'
                   f'{esc(b.get("note", ""))}</text>')
        out.append(f'<text x="{left + bar_w + 32}" y="{ly + 31:.1f}" fill="#888888" font-size="9.5">'
                   f'{esc(b["start"])}–{esc(b["end"])}</text>')
    # the ruler: 2 MB steps in the address space, or the figure's own step over a band chart of something else
    if fig.get("ruler"):
        step = int(fig["ruler"], 16)
        mark = 0
        while mark <= size:
            y = top + mark * scale
            out.append(f'<line x1="{left - 6}" y1="{y:.1f}" x2="{left}" y2="{y:.1f}" stroke="#999999" '
                       f'stroke-width="0.8"/>')
            out.append(f'<text x="{left - 12}" y="{y + 3.5:.1f}" fill="#777777" font-size="9.5" '
                       f'text-anchor="end">${mark:02X}</text>')
            mark += step
    else:
        for mb in range(0, 17, 2):
            y = top + (mb << 20) * scale
            out.append(f'<line x1="{left - 6}" y1="{y:.1f}" x2="{left}" y2="{y:.1f}" stroke="#999999" '
                       f'stroke-width="0.8"/>')
            out.append(f'<text x="{left - 12}" y="{y + 3.5:.1f}" fill="#777777" font-size="9.5" '
                       f'text-anchor="end">${(mb << 20):06X}</text>')
    total = max(height + top + 34, (labels[-1][1] + 40) if labels else 0)
    out.insert(1, f'<rect width="{width}" height="{total}" fill="#ffffff"/>')
    out[0] = out[0].replace(f'height="{height + top + 40}"', f'height="{total}"').replace(
        f'0 0 {width} {height + top + 40}', f'0 0 {width} {total}')
    out.append("</svg>")
    return "\n".join(out) + "\n", width, total


def main_bands(chapter: Path) -> int:
    """The address-space figure: bands to scale, from the chapter's own `bands` table."""
    bands = read_bands(chapter)
    if "--list" in sys.argv:
        for b in bands:
            print(f"band {b['start']}-{b['end']:<8} {b['kind']:<9} {b['what']}")
        return 0
    fig = read_band_figure(chapter)
    svg, width, height = build_bands(chapter, bands, fig)
    target = chapter.parent / "figures" / f"{chapter.stem}.svg"
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(svg)
    print(f"drew {target.relative_to(ROOT)}  ({width}×{height}, {len(bands)} bands)")
    for b in bands:
        print(f"  band  {b['start']}-{b['end']:<8} {b['kind']:<9} {b['what']}")
    mpath = target.parent / "MANIFEST.json"
    entries = json.loads(mpath.read_text()) if mpath.exists() else []
    entries = [e for e in entries if e.get("file") != target.name]
    entries.append({
        "file": target.name,
        "chapter": chapter.relative_to(ROOT).as_posix(),
        "note": (f"{fig['title']}, {len(bands)} bands, from the chapter's band table" if fig.get("_fenced")
                 else f"the 24-bit address space to scale, {len(bands)} windows, from the chapter's band table"),
        "drawn_by": "book/tools/draw-blocks.py",
        "evidence": "derived: the chapter's own band table; the ranges come from the sources it names",
        "bands": len(bands),
        "width": width,
        "height": height,
        "bytes": target.stat().st_size,
        "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
    })
    mpath.write_text(json.dumps(entries, indent=2, ensure_ascii=False) + "\n")
    print(f"  entry  {mpath.relative_to(ROOT)}")
    return 0


def main() -> int:
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        raise SystemExit(__doc__)
    chapter = Path(args[0]).resolve()
    if "```bands" in chapter.read_text():
        return main_bands(chapter)
    figures = read_figures(chapter)
    if "--list" in sys.argv:
        for i, fig in enumerate(figures):
            print(f"figure {i + 1} ({fig['layout']}) -> {target_for(chapter, i).relative_to(ROOT)}")
            for b in fig["blocks"]:
                print(f"  block {b['id']:<12} {b['title']}: {b['detail']}")
            for e in fig["edges"]:
                print(f"  wire  {e['from']:<12} -> {e['to']:<12} [{e['group']}] {e['wires']}")
        return 0
    rc = 0
    for i, fig in enumerate(figures):
        geom = dict(GEOMETRY[fig["layout"]], name=fig["layout"])
        blocks, edges = fig["blocks"], fig["edges"]
        svg, width, height, boxes, label_rects, segments, legend_rect = build_svg(blocks, edges, geom)
        problems = audit(blocks, edges, width, height, boxes, label_rects, segments, legend_rect)
        if problems:
            for p in problems:
                print(f"  figure {i + 1} GEOMETRY {p}")
            print(f"figure {i + 1} has {len(problems)} geometry defect(s); nothing written")
            rc = 1
            continue
        target = target_for(chapter, i)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(svg)
        print(f"drew {target.relative_to(ROOT)}  ({width}×{height}, {len(blocks)} blocks, "
              f"{len(edges)} wires, layout {geom['name']})")
        for b in blocks:
            print(f"  block {b['id']:<12} {b['title']}")
        for e in edges:
            print(f"  wire  {e['from']:<12} -> {e['to']:<12} {e['group']:<10} {e['wires']}")
        mpath = target.parent / "MANIFEST.json"
        entries = json.loads(mpath.read_text()) if mpath.exists() else []
        note = fig["note"] or next((b["detail"] for b in blocks if b["id"] == "scu"), "")
        entries = [e for e in entries if e.get("file") != target.name]
        entries.append(manifest_entry(chapter, target, blocks, edges, note, width, height))
        mpath.write_text(json.dumps(entries, indent=2, ensure_ascii=False) + "\n")
        print(f"  entry  {mpath.relative_to(ROOT)}")
    return rc


if __name__ == "__main__":
    raise SystemExit(main())
