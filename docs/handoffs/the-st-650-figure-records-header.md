# #650 — the figure kit's records header: closing state (executed and closed)

> **Executed and closed 2026-12-27** on `the-st` `origin/main` `8a0e5594` (the ticket was filed
> from #574 with no brief — its body was the program; #622's brief landed above the fix in the
> same window). Fix: `the-st` PR **#651** merged as **`fa7c9943`** (`Merge #650: the figure
> kit's records header right-aligns the byte total`; commit `97966255`). Companion page
> rebuild: `the-st-software` PR **#33** merged as **`e691da0c`** (branch `650-page-rebuild`).
> Ticket **#650** is done; the record is `the-st-650-after-figure-records-header.md`.
>
> **#650 is over.** The `records` figure header now draws the byte total right-aligned at the
> bar's right end (`x = barX + barWidth` = 624, `text-anchor="end"`) instead of after a guessed
> width of the record name: `SpawnRecord` / `6 B` in the real guide's figure 8·1 is clear, and
> the page in `the-st-software` is rebuilt with the fixed kit. `check-guide-figures` carries
> `SpawnRecord` 6 B beside `Exit` 10 B and pins the header's coordinates (30 → 31 `  ok  `).

## Next ticket

Not a brief from this sitting: the newest brief on `main` is **`the-st-622-emutos-residue.md`**
(#622 item 5 — the 416 address-named data pieces and the 5 298 `L_` labels; written on
`d40b5347`, re-taken above the #650 fix and unchanged by it). On the guide track the frontier
is unchanged: **#566** (C4 interactive maps — follows #574, anchors left in chapter 8 and
commented on the ticket), then **#567** (C5 overlays), **#568** (C6 GIFs), **#570** (D2
external art), **#562** (B2 the sound players), **#576** (E1 the v2 excerpts, blocked by
#562), **#577** (E2 the closing sweep).

What #650 settles for them:

- No record name in a figure is measured by a character constant any more: a `records`
  header's byte total is right-aligned at the bar's end (624, `text-anchor="end"`), so a
  longer declaration name cannot collide with it; do not shorten a declaration's record name.
- The fixture's `TextX(svg, text)` coordinate read is the pattern for a future
  header/label alignment row: a figure's alignment is pinned from the rendered SVG, not by
  tuning a constant.
- A kit fix is not visible in the book until `the-st-software`'s page is rebuilt with the
  fixed `analysis-cli guide build`; land the two as a pair (#651 + #33 here).

## 1. What the tree hands you (re-taken on `8a0e5594`)

- `src/TheST.Emulator/Analysis/Guide/Figures/GuideFigureSpans.cs` — the records header: the
  name at `margin` (24); the total at `barX + barWidth` (624) with `text-anchor="end"`; no
  per-character width estimate.
- `tools/validation-harness/CheckGuideFigures.cs` — the records fixture: `Exit` 10 B (4 field
  cells) and `SpawnRecord` 6 B (5 field cells), rulers `+00..+09` and `+00..+05`; a
  `TextX(svg, text)` helper; a header row pinning the name at x 24, the totals at x 624
  (`text-anchor="end"` twice) and the old `x="121.6"` absent.
- `Analysis/Guide/README.md` (the `records` fence row) and `design/analysis-toolchain.md`
  (the `check-guide-figures` row) describe the right-aligned total; the design row reads
  31 `  ok  `.
- Witnesses on `8a0e5594`: `check-guide-figures` **31 `  ok  `**, 0 FAIL; `check-guide`
  **52 `  ok  `**, 0 FAIL; `check-citations` PASS; `check-layers` PASS; `TheST.sln` Debug and
  Release 0 errors; `analysis-cli` Release builds.
- The book (`the-st-software` `e691da0c`): 17 markdown files, 3 437 lines (unchanged);
  `guide build` 2 810 469 B, sha256 `608d0666f1b004efed273fa96384e258f47dbbb08546387d2a1e8d16d724ccd2`,
  16 figures, 0 issues, clean; `guide check` clean (0 failures, 16 svgs, 128 hrefs, 145 ids,
  22 banned rules / 0 tokens); `check-citations` (4 projects, store, ledger) 17 / 275 / 0 /
  449 / **0 unresolved**; banned-token grep 0. Only `revivals/rick-dangerous/guide/rick-dangerous-guide.html`
  differs from `f539092` (five lines: the five record totals in 8·1 and 9·1).
- `src/TheST.Machine` untouched (`git diff fa7c9943 -- src/TheST.Machine` empty); `the-st`
  sources content-address `343a5c04…` (moved from `d0bb9834…` by #650's own `src/tools`
  edit); `banned-tokens.txt` untouched; `img/` 65, `audio/` 35, `levels.json` sha256
  `6e65d07a…7047` unchanged.

## 2. Residue (not #650's)

- #622's brief (`the-st-622-emutos-residue.md`) and #475 (this repo's `book/`: 5 stale bus
  sentences), and the Reverse-C tickets #595/#612/#616/#620 — filed, not this ticket's.
- The guide track's open tickets: #566, #567, #568, #570, #562, #576, #577 as above.
- No kit or guide defect was found beside #650.
