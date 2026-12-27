# #571 — the figure kit: closing state (executed and landed)

> **Executed and closed 2026-12-27** on `origin/main` `341da4e6`, slice `994f789e`, PR #646, merged as `c88518d4`. Ticket
> **#571** (map #549, handle D3) is done; the record is `the-st-571-after-figure-kit.md`. The
> numbers below were re-taken on `341da4e6` and `994f789e` (host `7aecd6e9d21c`); the guide is
> `the-st-software` `main` `26901c7`.
>
> The kit lives inside the builder (`Analysis/Guide/Figures/`), so **no chapter needs a new tool**:
> a chapter writes its figures as fenced tables and `analysis-cli guide build <guide-dir>` renders
> them in place as inline `<svg>`. The four chapter tickets **#572–#575** (briefs on `main`) are
> the consumers and are unblocked; #564 (stitched maps) is in flight and independent; #566–#568,
> #562, #576 and #577 come after the chapters.

## Next ticket

The **four chapter rewrites** — #572 (chapters 4–5 and 15), #573 (6–7), #574 (8–9), #575 (10–12) —
in parallel, each in `the-st-software`. Their briefs' §2 figure tables name the sixteen figures;
each figure is now a fence group in `src/TheST.Emulator/Analysis/Guide/README.md`:

| figure (brief) | fences to write |
|---|---|
| 4·1 the machine (block map) | `blocks` + `edges` + `layout` (`kind = map`, one `column row` per block) + `figure` |
| 4·2 the game in memory, 5·1 the body image (address layout) | `bands` (`start \| end \| what \| kind \| note`) + `figure` (hex `ruler`) |
| 4·3 the boot chain, 7·2 map → macro tile → tile → screen (chain) | `blocks` + `edges` + `figure` — **no `layout` fence**: the blocks stack in declaration order |
| 6·1 the screen flow, 10·1 Rick's states (state diagram, cycles) | `blocks` + `edges` + `layout` (`kind = flow`) + `figure`; a back-edge routes through the gaps below or beside the grid |
| 8·1 the records of a level, 9·1 the entity record (records) | `records` (`record \| total \| offset \| size \| field \| note`) + `figure` |
| 7·1 a pixel, a plane, a colour (bits) | `bits` (`row \| from \| to \| kind \| label \| note`) + `figure` |
| 6·1/7·3 the frame, flip and fade, 9·2 the 326-frame timeline, 11·1 the bonus countdown (timing) | `grid` (`length \| unit \| step \| major`) + `signals` (`row \| lane \| from \| to \| level \| label \| pitch \| count`) + `figure` |

## 1. What the tree hands you (re-taken on `994f789e`)

| fact | value |
|---|---|
| the kit | `src/TheST.Emulator/Analysis/Guide/Figures/{GuideFigureKit,GuideFigurePaint,GuideFigureBlocks,GuideFigureSpans,GuideFigureTiming}.cs`, called from `GuideMarkdown.Render`; the fence vocabulary, the colour catalogues, the caption rule, the failure list and the differences from the book's tools are in **`Analysis/Guide/README.md`** § "Figures — the fence vocabulary" |
| the fences | primaries `blocks`, `bands`, `records`, `bits`, `grid`; companions `edges`, `layout` (blocks), `signals` (grid), `figure` (any) — a companion attaches to the nearest primary before it |
| what the build prints | `figures` (new count in `guide build`'s payload); `svgs` (new count in `guide check`'s payload) |
| what the build refuses | `figure-fence` (unknown layout kind, missing/doubled/misplaced companion), `figure-row` (not a pipe table, unknown or missing column, bad cell count, not a number, not hex, no rows), `figure-edge` (unknown block or group), `figure-cell` (block with no cell, cell with no block, two blocks in one cell), `figure-span` (end < start, unknown kind, field past total, fields/bit spans overlapping, bits outside 0..63), `figure-signal` (off the grid, outside the line, reversed, level not 0/1, two lanes on a row, a lane on two rows, overlap, repeat past the line, rows not 1..n), `figure-geometry` (wire crossing a block, label over a block or a label, anything off the frame) — each names the chapter, the rule and the line, and the figure is not drawn |
| what the check refuses | `svg-external` (an inline `<svg>` with an `href`/`xlink:href` that is not `#…`, a `url(…)` that is not an `#id`, an `<image>` or a webfont), `figure-unexpanded` (a figure fence left as a code block or as text) |
| the colour words | wire groups: `bus`, `memory`, `video`, `sound`, `interrupt`, `select`, `input`, `grant`, `storage`, `flow`, `data`, `state`, `trigger`; layout kinds: `ram`, `rom`, `cartridge`, `io`, `input`, `screen`, `storage`, `sound`, `system`, `fault`, `hole`, `free`, `code`, `data`, `workspace`, `image`, `header`, `palette`, `index`, `colour`, `plane`, `bit` — an unknown word fails |
| the tree's rows | `check-guide` **34** `  ok  ` (unchanged), **`check-guide-figures` 30** `  ok  ` (new, a `scripts/validate.sh` row: 13 failure fixtures, 4 check-rule fixtures, a banned-token label, 7 figures read back) |
| the real guide | 17 files, 2 556 lines, **no figure fence**; `guide build` reproduces the page to the byte (2 613 772 B, sha256 `48169b71…`, figures 0); `guide check` clean (0 svgs); `scripts/guide-check.sh` clean |
| the book's precedent | `book/tools/draw-blocks.py`, `draw-timing.py` — the names the kit mirrors; where the guide differs: `records` and `bits` are new, the cells live in the chapter's `layout` fence, `flow` carries cycles |

## 2. Residue (not #571's)

- **#572–#575** write the sixteen figures (see the table above) and rebuild the page; #564 is in
  flight; #566–#568, #562, #576, #577 follow the chapters.
- A figure's labels are visible text: `banned-tokens.txt` is matched against the SVG's `<text>`
  too — a label that trips a rule is the chapter's reword, never the kit's to exempt.
- The machine gates were not run for #571 (tooling only); `check-guide-figures` is a `validate.sh`
  row and was run directly (`30 ok`).
