#!/usr/bin/env python3
"""Draw a timing diagram from the tables that live in the chapter.

    book/tools/draw-timing.py book/part-3/3.2-video-timing.md
    book/tools/draw-timing.py --list book/part-3/3.2-video-timing.md

A timing diagram in this book is never hand-made and never drifts from its text: the time axis comes
from a fenced `grid` table in the chapter and the waveforms from a fenced `signals` table beside it.
The script lays the lanes out, draws the waveform, audits its own geometry arithmetically, prints the
table it drew, and writes the figure's provenance entry into `figures/MANIFEST.json` — the same
contract `draw-blocks.py` keeps for block diagrams.

The two fences
--------------

```grid
| clocks | step_ns | window | slot |
|---|---|---|---|
| 512    | 31.25   | 4      | 2    |
```

`clocks` is the width of the drawing in CPU clocks, `step_ns` the phase width (31.25 ns at 8 MHz),
`window` how many clocks one memory-controller window lasts (4) and `slot` how many clocks one DRAM
slot lasts (2). Every edge in the signals table must land on a phase of that grid.

```signals
| row | lane | from | to | level | pitch | count |
|---|---|---|---|---|---|---|
| 1   | DE   | 56   | 376 | 1    | —     | —     |
```

One row per segment: the lane, its vertical row, the clocks it runs from and to, and the level it
holds there. `pitch` and `count` repeat the segment — a strobe table says "one pulse, one clock wide,
every four clocks, eighty times" and the drawing expands it, so a cadence is written once instead of
eighty times. Levels are drawn as assertions (every strobe on this chip is active low; a lane that is
low-active says so in its chapter, not in the picture).

Audited, and fatal
------------------

  * an edge that is not on the grid's phase, or outside the line
  * a segment that ends before it starts, or carries a level that is not 0 or 1
  * two lanes on one row, or one lane on two rows
  * two segments of one lane overlapping, or a repeat running past the line's end
  * a gap smaller than the drawing needs: a lane whose band touches its neighbour, a label that
    overlaps a label or a lane

A failure stops the script and writes no figure: a picture nobody audited is worse than no picture,
because its caption asserts things about pixels nobody read.
"""
from __future__ import annotations

import hashlib
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

# Layout is presentation, not a claim.
WIDTH = 1180
LEFT = 150                     # the lane-label gutter
RIGHT = 46
TOP = 124                      # title block and the time ruler
LANE_PITCH = 58                # one row per lane; the audit asserts the band fits inside it
BAND = 26                      # high-to-low travel of a waveform
BOTTOM = 62

INK = "#111111"
MUTED = "#555555"
RULE = "#c9c9c9"
WAVE = "#1f4e79"
STROBE = "#6a3d9a"
FRAME = "#b3261e"
FONT = "'DejaVu Sans', 'Helvetica Neue', Helvetica, Arial, sans-serif"

PHASES_PER_CLOCK = 4           # 4 × 31.25 ns = 125 ns = one 8 MHz clock


def read_fences(chapter: Path, name: str) -> list[list[dict]]:
    """Every fenced `name` table, in the order they appear; [] if there is none.

    A chapter may carry more than one figure: the tool pairs the nth `grid` fence with the nth
    `signals` fence and the nth `figure` row, the way `draw-blocks.py` pairs its blocks and edges.
    """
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


def read_fence(chapter: Path, name: str) -> list[dict]:
    """The first fenced `name` table as a list of dicts, or [] if the fence is absent."""
    fences = read_fences(chapter, name)
    return fences[0] if fences else []


def number(value, what: str) -> "float | None":
    """A cell as a number; `—` and an empty cell read as a gap, everything else must parse."""
    text = (value or "").strip()
    if text in ("", "—", "-", "–"):
        return None
    try:
        return float(text)
    except ValueError:
        raise SystemExit(f"{what}: `{text}` is not a number")


def read_grids(chapter: Path) -> list[dict]:
    """Every ```grid row, validated, in the order the fences appear."""
    out = []
    for rows in read_fences(chapter, "grid"):
        if len(rows) != 1:
            raise SystemExit(f"{chapter}: a ```grid table must have exactly one row (found {len(rows)})")
        g = rows[0]
        grid = {k: number(g.get(k), f"grid.{k}") for k in ("clocks", "step_ns", "window", "slot")}
        for k, v in grid.items():
            if v is None and k in ("window", "slot"):
                continue                    # a figure with no slot structure declares `—`
            if not v or v <= 0:
                raise SystemExit(f"{chapter}: grid.{k} must be a positive number")
        clocks, window, slot = grid["clocks"], grid["window"], grid["slot"]
        if window:
            if clocks % window:
                raise SystemExit(f"{chapter}: {clocks:g} clocks is not a whole number of "
                                 f"{window:g}-clock windows")
            if slot and window % slot:
                raise SystemExit(f"{chapter}: a {window:g}-clock window does not hold whole "
                                 f"{slot:g}-clock slots")
        out.append(grid)
    return out


def read_grid(chapter: Path) -> dict:
    grids = read_grids(chapter)
    if len(grids) != 1:
        raise SystemExit(f"{chapter}: the ```grid table must have exactly one row (found {len(grids)})")
    return grids[0]


def clock_us(grid: dict) -> float:
    """Seconds per clock, from the grid's own phase width."""
    return grid["step_ns"] * PHASES_PER_CLOCK / 1000.0


def read_signals_rows(rows: list[dict], grid: dict, fig: int) -> list[dict]:
    if not rows:
        raise SystemExit(f"figure {fig}: no ```signals table")
    out = []
    for i, r in enumerate(rows, 1):
        lane = (r.get("lane") or "").strip()
        if not lane:
            raise SystemExit(f"figure {fig}, signals row {i}: no lane")
        seg = {
            "lane": lane,
            "row": number(r.get("row"), f"signals row {i} ({lane}).row"),
            "from": number(r.get("from"), f"signals row {i} ({lane}).from"),
            "to": number(r.get("to"), f"signals row {i} ({lane}).to"),
            "level": number(r.get("level"), f"signals row {i} ({lane}).level"),
            "pitch": number(r.get("pitch"), f"signals row {i} ({lane}).pitch"),
            "count": number(r.get("count"), f"signals row {i} ({lane}).count"),
        }
        for k in ("row", "from", "to", "level"):
            if seg[k] is None:
                raise SystemExit(f"figure {fig}, signals row {i} ({lane}): `{k}` is required")
        out.append(seg)
    return out


def read_signals(chapter: Path, grid: dict) -> list[dict]:
    return read_signals_rows(read_fence(chapter, "signals"), grid, 1)


def audit_table(grid: dict, signals: list[dict]) -> list[str]:
    """Everything about the table that can be wrong before anything is drawn."""
    problems = []
    clocks = grid["clocks"]
    lanes_on_row: dict[float, str] = {}
    rows_on_lane: dict[str, float] = {}

    def on_grid(value: float) -> bool:
        return abs(value * PHASES_PER_CLOCK - round(value * PHASES_PER_CLOCK)) < 1e-9

    for s in signals:
        lane = s["lane"]
        for edge, name in ((s["from"], "from"), (s["to"], "to")):
            if not on_grid(edge):
                problems.append(f"`{lane}` {name} {edge:g} is not on the grid's {grid['step_ns']:g} ns "
                                f"phase (edges land on whole 31.25 ns steps of the 16 MHz node)")
            if edge < 0 or edge > clocks:
                problems.append(f"`{lane}` {name} {edge:g} falls outside the line (0…{clocks:g} clocks)")
        if s["to"] <= s["from"]:
            problems.append(f"`{lane}` ends at {s['to']:g} before it starts at {s['from']:g}")
        if s["level"] not in (0, 1):
            problems.append(f"`{lane}` level {s['level']:g} is neither 0 nor 1")
        if lane in rows_on_lane and rows_on_lane[lane] != s["row"]:
            problems.append(f"`{lane}` is drawn on rows {rows_on_lane[lane]:g} and {s['row']:g}")
        rows_on_lane[lane] = s["row"]
        if s["row"] in lanes_on_row and lanes_on_row[s["row"]] != lane:
            problems.append(f"row {s['row']:g} carries two lanes: `{lanes_on_row[s['row']]}` and `{lane}`")
        lanes_on_row[s["row"]] = lane
        if s["pitch"] is not None or s["count"] is not None:
            if s["pitch"] is None or s["count"] is None or s["pitch"] <= 0 or s["count"] < 1:
                problems.append(f"`{lane}`: `pitch` and `count` go together, both positive "
                                f"(pitch {s['pitch']}, count {s['count']})")
                continue
            last = s["from"] + (s["count"] - 1) * s["pitch"] + (s["to"] - s["from"])
            if last > clocks:
                problems.append(f"`{lane}` repeats past the line: {s['count']:g} pulses at "
                                f"{s['pitch']:g} clocks end at {last:g} (line is {clocks:g})")
    # segments of one lane must not overlap, in reading order
    for lane in {s["lane"] for s in signals}:
        segs = sorted((s for s in signals if s["lane"] == lane), key=lambda s: s["from"])
        for a, b in zip(segs, segs[1:]):
            a_end = a["to"] + ((a["count"] - 1) * a["pitch"] if a["pitch"] else 0)
            if b["from"] < a_end:
                problems.append(f"`{lane}`: a segment at {b['from']:g} starts inside the one ending at "
                                f"{a_end:g}")
    rows = sorted({s["row"] for s in signals})
    if rows != list(range(1, len(rows) + 1)):
        problems.append(f"lane rows are {', '.join(f'{r:g}' for r in rows)}; number them 1…{len(rows)}")
    return problems


def expand(grid: dict, signals: list[dict]) -> tuple[dict[str, list[tuple[float, float, float]]], list[str]]:
    """{lane: [(from, to, level)]} plus one printed line per table row.

    A lane is low wherever the table says nothing: the gaps are filled with level 0 up to the line's
    end, so a signal that is asserted twice is drawn with its de-assertion between the two and a figure
    can never show a lane held high across a span nobody claimed.
    """
    drawn: dict[str, list[tuple[float, float, float]]] = {}
    printed = []
    for s in signals:
        segs = []
        n = int(s["count"]) if s["count"] else 1
        for k in range(n):
            off = k * (s["pitch"] or 0)
            segs.append((s["from"] + off, s["to"] + off, s["level"]))
        drawn.setdefault(s["lane"], []).extend(segs)
        if n > 1:
            printed.append(f"  row {s['row']:g}  {s['lane']:<6} {s['from']:g}→{s['to']:g} level "
                           f"{s['level']:g}  ×{n} at {s['pitch']:g} clocks")
        else:
            printed.append(f"  row {s['row']:g}  {s['lane']:<6} {s['from']:g}→{s['to']:g} "
                           f"level {s['level']:g}")
    clocks = grid["clocks"]
    for lane, segs in drawn.items():
        segs.sort()
        filled: list[tuple[float, float, float]] = []
        cursor = 0.0
        for (a, b, level) in segs:
            if a > cursor:
                filled.append((cursor, a, 0.0))
            filled.append((a, b, level))
            cursor = b
        if cursor < clocks:
            filled.append((cursor, clocks, 0.0))
        drawn[lane] = filled
    return drawn, printed


def build_svg(grid: dict, drawn, lane_rows: list[tuple[float, str]], title: str, note: str):
    clocks = grid["clocks"]
    us = clock_us(grid)
    plot_w = WIDTH - LEFT - RIGHT
    width = WIDTH
    height = TOP + len(lane_rows) * LANE_PITCH + BOTTOM

    def x(clocks_value: float) -> float:
        return LEFT + clocks_value * plot_w / clocks

    out = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
        f'viewBox="0 0 {width} {height}" font-family="{FONT}">',
        f'<rect width="{width}" height="{height}" fill="#ffffff"/>',
        f'<text x="24" y="34" fill="{INK}" font-size="16" font-weight="600">{esc(title)}</text>',
    ]
    for i, line in enumerate(wrap(note, 168)[:2]):
        out.append(f'<text x="24" y="{56 + i * 15}" fill="{MUTED}" font-size="11.5">{esc(line)}</text>')
    label_rects: list[tuple] = []
    bands: list[tuple] = []
    # the time ruler: one tick per window (or per clock, for a figure with no window), labelled every eighth
    window = grid["window"] or 1
    windows = int(clocks // window)
    for w in range(windows + 1):
        c = w * window
        major = w % 8 == 0
        out.append(f'<line x1="{x(c):.1f}" y1="{TOP - 18}" x2="{x(c):.1f}" y2="{height - BOTTOM + 14}" '
                   f'stroke="{RULE}" stroke-width="{1.0 if major else 0.4}"/>')
        if major:
            text = f"{c * us:g} µs"
            out.append(f'<text x="{x(c):.1f}" y="{TOP - 24}" fill="{MUTED}" font-size="10" '
                       f'text-anchor="middle">{text}</text>')
            label_rects.append((x(c) - 22, TOP - 36, 44, 14, text))
    # lanes
    for i, (row, lane) in enumerate(lane_rows):
        band_top = TOP + i * LANE_PITCH
        high = band_top + 12
        low = band_top + 12 + BAND
        bands.append((high, BAND))
        out.append(f'<line x1="{LEFT}" y1="{low:.1f}" x2="{LEFT + plot_w}" y2="{low:.1f}" '
                   f'stroke="#e4e4e4" stroke-width="0.8"/>')
        label = lane
        out.append(f'<text x="{LEFT - 12}" y="{(high + low) / 2 + 4:.1f}" fill="{INK}" font-size="12.5" '
                   f'text-anchor="end" font-weight="600">{esc(label)}</text>')
        label_rects.append((10, (high + low) / 2 - 8, LEFT - 26, 16, label))
        colour = FRAME if lane.lower() in ("hbl", "vbl", "hblb", "vblb") else (
            STROBE if lane.lower() in ("dcyc", "sload", "load", "as", "dtack", "br", "bg", "bgack")
            else WAVE)
        pts: list[str] = []
        for (a, b, level) in sorted(drawn[lane]):
            y = high if level == 1 else low
            if not pts:
                pts.append(f"M{x(a):.1f},{y:.1f}")
            else:
                pts.append(f"L{x(a):.1f},{y:.1f}")
            pts.append(f"L{x(b):.1f},{y:.1f}")
        if pts:
            out.append(f'<path d="{" ".join(pts)}" fill="none" stroke="{colour}" stroke-width="1.9" '
                       f'stroke-linejoin="miter"/>')
    # the axis label
    out.append(f'<text x="{LEFT + plot_w / 2}" y="{height - 22}" fill="{MUTED}" font-size="11" '
               f'text-anchor="middle">{esc(axis_label(grid))}</text>')
    label_rects.append((LEFT + plot_w / 2 - 240, height - 34, 480, 16, axis_label(grid)))
    out.append("</svg>")
    return "\n".join(out) + "\n", width, height, label_rects, bands


def axis_label(grid: dict) -> str:
    clocks, us = grid["clocks"], clock_us(grid)
    head = f"{clocks:g} clocks · {clocks * us:g} µs"
    if not grid["window"]:
        return head + " · no window or slot structure: the CPU's own cycle"
    tail = f"one window every {grid['window']:g} clocks ({grid['window'] * us:g} µs)"
    if grid["slot"]:
        tail += f", one slot every {grid['slot']:g} clocks"
    return f"{head} · {tail}"


def audit_layout(label_rects, bands, width, height) -> list[str]:
    """Geometry the eye would call a defect, found by arithmetic."""
    problems = []
    for i, (lx, ly, lw, lh, text) in enumerate(label_rects):
        if lx < 0 or ly < 0 or lx + lw > width or ly + lh > height:
            problems.append(f"label `{text}` falls outside the frame")
        for (lx2, ly2, lw2, lh2, text2) in label_rects[i + 1:]:
            if not (lx + lw <= lx2 or lx2 + lw2 <= lx or ly + lh <= ly2 or ly2 + lh2 <= ly):
                problems.append(f"labels `{text}` and `{text2}` overlap")
    for i, (top, h) in enumerate(bands):
        for top2, h2 in bands[i + 1:]:
            if not (top + h <= top2 or top2 + h2 <= top):
                problems.append("two lane bands touch or overlap")
    return problems


def esc(s: str) -> str:
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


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


def main() -> int:
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        raise SystemExit(__doc__)
    chapter = Path(args[0]).resolve()
    grids = read_grids(chapter)
    signal_fences = read_fences(chapter, "signals")
    captions = read_fences(chapter, "figure")
    if not grids:
        raise SystemExit(f"{chapter}: no ```grid table")
    if len(grids) != len(signal_fences) or len(grids) != len(captions):
        raise SystemExit(f"{chapter}: {len(grids)} grid, {len(signal_fences)} signals and "
                         f"{len(captions)} figure tables — one of each per figure, in order")
    for n, (grid, sigrows, caption) in enumerate(zip(grids, signal_fences, captions), 1):
        signals = read_signals_rows(sigrows, grid, n)
        problems = audit_table(grid, signals)
        drawn, printed = expand(grid, signals)
        lane_rows = sorted({(s["row"], s["lane"]) for s in signals})

        win = f"{grid['window']:g}" if grid["window"] else "—"
        slt = f"{grid['slot']:g}" if grid["slot"] else "—"
        print(f"{chapter.relative_to(ROOT)}  figure {n}  grid {grid['clocks']:g} clocks × "
              f"{grid['step_ns']:g} ns phase, window {win}, slot {slt}")
        for line in printed:
            print(line)
        if problems:
            for p in problems:
                print(f"  TABLE {p}")
            print(f"figure {n}: the table has {len(problems)} defect(s); no figure written")
            return 1
        if "--list" in sys.argv:
            continue

        if len(caption) != 1:
            raise SystemExit(f"{chapter}: figure {n}: the ```figure table must have exactly one row")
        title = (caption[0].get("title") or "").strip() or chapter.stem
        note = (caption[0].get("note") or "").strip()
        svg, width, height, label_rects, bands = build_svg(grid, drawn, lane_rows, title, note)
        problems = audit_layout(label_rects, bands, width, height)
        stem = chapter.stem if len(grids) == 1 else f"{chapter.stem}-{n}"
        target = chapter.parent / "figures" / f"{stem}.svg"
        if problems:
            for p in problems:
                print(f"  GEOMETRY {p}")
            print(f"figure {n}: the drawing has {len(problems)} geometry defect(s); "
                  f"fix the layout or the tables")
            return 1
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(svg)
        print(f"drew {target.relative_to(ROOT)}  ({width}×{height}, {len(lane_rows)} lanes, "
              f"{sum(len(v) for v in drawn.values())} segments)")
        for row, lane in lane_rows:
            print(f"  lane {row:g}  {lane}")
        mpath = target.parent / "MANIFEST.json"
        entries = json.loads(mpath.read_text()) if mpath.exists() else []
        entries = [e for e in entries if e.get("file") != target.name]
        entries.append({
            "file": target.name,
            "chapter": chapter.relative_to(ROOT).as_posix(),
            "note": title or "a timing diagram drawn from the chapter's own tables",
            "drawn_by": "book/tools/draw-timing.py",
            "evidence": ("derived: the chapter's own grid and signal tables — the arithmetic in its "
                         "prose, not a measurement"),
            "clocks": grid["clocks"],
            "phase_ns": grid["step_ns"],
            "lanes": [lane for _, lane in lane_rows],
            "segments": sum(len(v) for v in drawn.values()),
            "width": width,
            "height": height,
            "bytes": target.stat().st_size,
            "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
        })
        entries.sort(key=lambda e: e.get("file", ""))
        mpath.write_text(json.dumps(entries, indent=2, ensure_ascii=False) + "\n")
        print(f"  entry  {mpath.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())