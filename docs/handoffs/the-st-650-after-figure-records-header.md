# #650 — the figure kit's records header: the after-record

> **Landed 2026-12-27** on `the-st` `origin/main` `fa7c9943`, host `7aecd6e9d21c`. Ticket
> **#650** (filed from #574), one sitting. Fix: `the-st` PR **#651** merged as **`fa7c9943`**
> (`Merge #650: the figure kit's records header right-aligns the byte total`; commit
> `97966255`). Companion page rebuild: `the-st-software` PR **#33** merged as **`e691da0c`**
> (branch `650-page-rebuild`). No brief was written: the ticket's body was the program.

**Done is met.** The `records` header no longer measures the record name: the byte total is
right-aligned at the bar's right end (`x = barX + barWidth` = 624, `text-anchor="end"`). In the
real guide's figure 8·1 (`the-st-software`, four records) the header `SpawnRecord` / `6 B` is
clear, and all five record totals (8·1's four, 9·1's `Entity`) sit at x 624.

## Commits

- `the-st` `97966255` / merged **`fa7c9943`** — `GuideFigureSpans.cs` (RenderRecords header: no
  width estimate; right-aligned total), `CheckGuideFigures.cs` (the records fixture gains
  `SpawnRecord` 6 B beside `Exit` 10 B; a new `TextX` helper and a row pinning the totals at
  x 624 `text-anchor="end"`, the name at x 24, and the old estimate `x="121.6"` absent),
  `Analysis/Guide/README.md` (records fence row) and `design/analysis-toolchain.md` (the
  `check-guide-figures` row, 30 → 31 `  ok  `).
- `the-st-software` PR **#33** merged as **`e691da0c`** — the page rebuilt by `guide build`
  with the fixed kit (one file, five lines: the five record totals).

## Witnesses

| witness | before | after |
|---|---|---|
| `check-guide-figures` (Debug harness) | 30 `  ok  ` | **31 `  ok  `**, 0 FAIL: the records fixture now draws two bars (Exit 10 B, 4 field cells; SpawnRecord 6 B, 5 field cells), rulers `+00..+09` and `+00..+05`, and the new row reads the name at x 24 and the totals at x 624 (`text-anchor="end"`) |
| `check-guide` | 52 `  ok  ` | **52 `  ok  `**, 0 FAIL |
| `check-citations` / `check-layers` (harness) | PASS / PASS | PASS / PASS |
| `TheST.sln` Debug + Release, `analysis-cli` Release | — | 0 errors each |
| `guide build` on the real guide (`the-st-software` `f539092`, old kit) | 2 810 386 B, sha256 `a44e8d8f…`, 16 figures, 0 issues | **2 810 469 B**, sha256 `608d0666f1b004efed273fa96384e258f47dbbb08546387d2a1e8d16d724ccd2`, 16 figures, 0 issues, clean |
| `guide check` on that page | clean, 16 svgs | clean, 0 failures, 16 svgs, 22 banned rules / 0 tokens |
| `check-citations` on that guide (4 projects, store, ledger) | 17 / 275 / 0 / 449 / 0 unresolved | unchanged, **0 unresolved** |
| banned-token grep over `guide/*.md` | 0 | 0 |
| figure 8·1 read back at 1:1 in a browser | `SpawnRecord6 B` — name overlapped its total by ~2 px | `SpawnRecord` at the left, `6 B` right-aligned at the bar's end, no overlap; 8·1's four totals and 9·1's `76 B` at x 624 |
| `src/TheST.Machine` | — | untouched |

**The sharpest proof**: the new `check-guide-figures` row reads the coordinates out of the
rendered SVG (name x 24, totals x 624 `text-anchor="end"`, old `x="121.6"` absent) and the
real guide's figure 8·1, rebuilt and opened at 1:1, shows the long name clear of its total.

## Why it happened, and traps for the kit

1. **The header measured text with a made-up constant.** The name is 13 px bold and the total
   was placed at `margin + 6 + Name.Length * 7.6 + 8`; DejaVu Sans Bold 13 px is 99.9 px wide
   for `SpawnRecord` (≈ 9.1 px per char, `W` 14.3), so the estimate underran by ~2 px. The
   fix removes the estimate instead of tuning it: right-align at the bar's end, where the
   bar's own geometry (600 px) bounds the row.
2. **The fixture's record name was 4 characters (`Exit`)**, so the check could not see the
   collision; it now carries `SpawnRecord` (11). Any figure whose label is measured by a
   constant needs a long-name row in the fixture, not only a short one.
3. **A kit fix is not visible in the book until the page is rebuilt in `the-st-software`**:
   the guide's page is committed there, so the fix landed as a pair of PRs (`fa7c9943` in
   `the-st`, `e691da0c` in `the-st-software`).

## The bar as it now stands (merged `the-st` `fa7c9943`, `the-st-software` `e691da0c`)

`check-guide-figures` 31 `  ok  `, `check-guide` 52 `  ok  `, `check-citations` PASS,
`check-layers` PASS, `TheST.sln` Debug and Release 0 errors, `analysis-cli` Release builds;
`guide build` on the real guide 2 810 469 B sha256 `608d0666…`, 16 figures, 0 issues;
`guide check` clean (16 svgs, 0 failures); `check-citations` 0 unresolved; banned grep 0;
guide 17 files / 3 437 lines unchanged; `src/TheST.Machine` untouched. No machine gate was run
(tooling and page only).

## Residue, not #650's

None found beside the ticket. The #574 record and closing brief no longer list #650 as
residue (updated in the same docs commit).
