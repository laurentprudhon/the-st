# #571 — the figure kit: the after-record

> **Executed and landed 2026-12-27** on `origin/main` `341da4e6` (`Merge #645`, #565's merge sha; the
> branch was cut there and nothing moved above it while the sitting ran), host `7aecd6e9d21c`.
> Ticket **#571** (map #549, handle D3), one sitting, **PR #646**, merged as **`MERGE_SHA`**.
> Slice: `994f789e` (code: the kit in `Analysis/Guide/Figures/`, the README's fence vocabulary,
> the two `guide check` rules, `check-guide-figures` as a `scripts/validate.sh` row, the design
> rows), then the docs commit (this record, the brief as the closing state). The real guide's tree
> (`the-st-software` `26901c7`) is untouched: `guide build` on it reproduces its page to the byte.

**Done is met.** A chapter declares its figures as fenced tables (`blocks`/`edges`/`layout`/
`figure`, `bands`, `records`, `bits`, `grid`/`signals`) and `guide build` emits each in place as
inline `<svg>` inside a `<figure class="guide-figure">` card — no file in `img/`, no data URI, no
link, no script, no browser; a malformed figure fails the build naming the chapter, the rule and
the line; `guide check` refuses an inline svg with an external reference and a figure fence left
unrendered; a fixture guide builds one figure of every kind with 30 assertions in the tree's own
row; and the page the guide is read as is unchanged to the byte.

## Witnesses

| witness | before | after |
|---|---|---|
| `check-guide-figures` (new row, `scripts/validate.sh`) | — | **30 `  ok  `**, 0 FAIL: a two-file fixture guide whose chapter carries one figure of every kind (block map, chain, flow with a back-edge, `bands`, `records`, `bits`, `grid`+`signals`) read back from the page's inline SVG; 13 tiny failure fixtures each red for its own reason at its own line; 4 check-rule fixtures red; a banned-token rule reading a figure's label |
| `check-guide` (the row #565 left) | 34 `  ok  ` | **34 `  ok  `**, 0 FAIL (unchanged) |
| `guide build` on the real guide (`the-st-software` `26901c7`, 17 files / 2 556 lines) | 2 613 772 B, sha256 `48169b710b6cc57ff450db37e0d7b7fd0ab603d8491bfe93834e66c20884b12c` | **same bytes, same sha256**, `figures` 0, clean, 0 issues — the kit is in the builder and the page did not move a byte |
| `guide check` on that page | clean, 0 svgs (no figure existed) | **clean**: 126 hrefs (125 anchors, 1 data download), 118 ids, 61 srcs, 62 data URIs, 2 palettes / 32 chips, 22 banned rules / 0 tokens, **0 svgs**; on the fixture page 7 svgs, 10 anchors, 17 ids |
| `scripts/guide-check.sh` (the real guide, from the software worktree) | clean | **clean**, exit 0 |
| the fixture's seven figures (read back in a browser at 127.0.0.1, and by the rows in `check-guide-figures`) | — | map: 3 boxes, 2 wires (bus, video), legend; chain: 3 stages top to bottom; flow: 3 boxes, 3 wires (2 fire + the death back-edge below the row); bands: 3 bars to scale, `$010000` ruler; records: Exit 10 B, 4 field cells, ruler `+00..+09`, table `+0x00..+0x08`; bits: 2 rows × 11 cells; timing: 2 lane waveforms, ruler 0/500/5000 frames, axis caption |
| `the-st.sln` Debug + Release, the harness project, `analysis-cli` Release | — | 0 errors each |
| `check-citations`, `check-layers` | PASS, 16 ok | **PASS**, **16 ok** |
| `src/TheST.Machine` | — | empty diff (`git diff 341da4e6 994f789e --stat -- src/TheST.Machine`) |

**The machine gates were not run** — the ticket is tooling only (its trap 10: `src/TheST.Machine`
unmoved, the machine's own rows not this ticket's bar). `scripts/validate.sh` gained the
`check-guide-figures` row; the row was run directly through the same Debug harness binary the gate
uses (`30 ok`).

## The sharpest proof: the page did not move, and seven figures were read from their render

The kit lives inside the builder (`Analysis/Guide/Figures/`, called from `GuideMarkdown.Render`), so
the witness that it is inert on a guide without figures is not a diff but the page itself:
`guide build` on `the-st-software` reproduces the committed 2 613 772-byte page at sha256
`48169b71…` — the same number #565 recorded — with `figures` 0. On the fixture guide the other half
is the reading: the seven inline SVGs were opened in a browser over 127.0.0.1 and each figure's
boxes, wires, labels, legend, ruler, field table, bit cells and waveforms match the rows that
declared them (the harness asserts the same readings from the page text).

## What moved beside the ticket

- **`design/analysis-toolchain.md`**: the `guide build` and `guide check` rows now describe the
  figure kit and its two page rules; a new `check-guide-figures` row carries the fixture summary
  (30 `  ok  `).
- **`Analysis/Guide/README.md`** gained the whole fence vocabulary (#572–#575 read it): the fences
  and their columns, the colour catalogues (13 wire groups, 22 layout kinds), the caption rule,
  what fails, and where the guide's names differ from the book's (`records` and `bits` are new;
  cells live in the chapter's `layout` fence; `blocks` with no layout fence is a chain; `flow`
  adds back-edges).
- **`guide build`'s payload** and **`guide check`'s payload** each gained one count: `figures`,
  `svgs`.

## Traps that turned out to be real

1. **A count without a prefix is decimal, not hex.** `TryCount` tried the hex parse first, so the
   fixture's `total` of `10` read as `0x10` and the records figure drew *Exit 16 B* with a ruler to
   `+0F` — caught by reading the figure back from its render, not by the build (the build was
   clean). Unprefixed counts are decimal; only `0x…`/`$…` are hex.
2. **Both ends of a wire are ports.** Keying the port spread by the source alone left an entering
   wire at mid-height on the same point where a leaving wire arrowed in (the flow fixture's death
   back-edge landed on the fire arrow at the title's right side). Ports are now collected per
   `(block, side)` for both terminals.
3. **A single-row grid has no gap row, a single-column chain has no gap column.** A back-edge in a
   one-row map indexed `gapY[-1]` (the harness's flow fixture threw); a chain's wire indexed
   `gapX[-1]`. Corridors now exist above and below the grid (`rows + 1` entries, indices 0…rows) and
   a one-column figure routes through the left margin corridor.
4. **A straight wire has one label candidate.** Two opposite wires between adjacent boxes with
   labels put both at the midpoint — the second had no free place. Labels are now tried at
   fractions along the segment and nudged perpendicularly off the wire, and the drawing is refused
   only when none fits (the fixture `label-no-place` proves the refusal with 8 parallel wires).
5. **A geometry audit's line is the offending row's, not the fence's.** `figure-geometry` first
   named the primary fence's line (line 3 of a chapter); it now names the wire or signal row's
   own line.
6. **Marker ids are page ids.** The page checker counts `id="…"`, and two figures in one chapter
   would both define `a-bus`; every marker is prefixed `{chapter-id}-fN-a-{group}`.
7. **Re-taken, not inherited:** `check-guide` was 34, not the brief's 33; the guide is 17 files /
   2 556 lines; the page 2 613 772 B / `48169b71…`; `src/TheST.Machine` unmoved.

## The bar as it now stands (taken at `994f789e`, the last code commit)

`check-guide` 34 `  ok  `, `check-guide-figures` 30 `  ok  `, `check-citations` PASS,
`check-layers` 16 `  ok  `, `TheST.sln` Debug and Release 0 errors, `analysis-cli` Release builds;
`guide build` on the real guide 2 613 772 B sha256 `48169b71…` (figures 0), `guide check` clean
(svgs 0, 0 failures); `scripts/guide-check.sh` clean. No gate stamp: the machine gates were not run
(tooling-only ticket). `src/TheST.Machine` unmoved; `the-st-software` untouched.

## Residue, not this ticket's

- **The sixteen figures** are the four chapter tickets' (#572–#575, briefs on `main`), each now
  unblocked: they write the fences in `Analysis/Guide/README.md`'s vocabulary and rebuild the page
  with `analysis-cli guide build <guide-dir>`, committing the page beside its markdown.
- **#564** (stitched maps, in flight and assigned) is independent of this kit; #566–#568, #562 and
  #576/#577 come after the chapters.
- Nothing was found beside the ticket that needed a ticket of its own.
