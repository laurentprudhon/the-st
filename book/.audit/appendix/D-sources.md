# Audit — `book/appendix/D-sources.md`

Second read: a delegated reader, 2026-11-30 (#116), against `research/ledger.json`, the chapters' `*Sources:*` lines,
`research/README.md` §3 and `book/README.md`. The **112 ledger rows and 71 path rows are compared to their sources by
check 8**; this read covered the five prose paragraphs.

| # | § | claim, in one line | source named | verdict | note |
|---|---|---|---|---|---|
| 27 | box | "the first is **outside the repository**: 112 of them"; "what is not listed: the vendors' manuals, the vendored emulators and the two TOS trees" | ledger | **overstated → fixed** | Ids 71–72 are paths inside the vendored Steem tree, not URLs, and the ledger numbers Hatari (29–33, 42–45), Steem (70–72) and four EmuTOS files (65–68). The box now says what is true: 112 entries, one number each, and what is *not* an entry is a document a chapter opens at a sheet. |
| 28 | §1 | `[n]` is row n of §2; "one URL, one id"; rule cited to `silicon-research-per-chip.md` §1 | that § | **wrong source → fixed** | That § is "The board's chips, from our own inventory". The rule is the ledger's own practice, so the line now cites `research/ledger.json` and `research/README.md` §3, and says "one entry per document" — a path inside the vendored tree is one of the entries. |
| 29 | §2 | 112 ids, in number order | ledger | found | ids 1–112 contiguous, version 1. |
| 30 | §3 | "this table answers the other direction" from research/README.md | chapters' sources | **overstated → fixed** | Both tables are path-to-chapters; what D adds is the design, docs and script files that index does not carry. Rewritten. |
| 31 | §4 | the vendored trees, the manuals and the TOS trees are not tracked by the ledger | ledger | **overstated → fixed** | The ledger tracks the vendored trees and the emulator sources by id; what it does not track is the service manuals and schematics (`atari-st-hardware/docs/downloads/`), and `tos1x` has no entry yet. Rewritten with the ids named. |

## What this audit changed

1. The box and §4: the ledger's scope stated correctly, with the ids that prove it (29–33, 42–45, 64–72).
2. §1: the numbering rule stated as the campaign's practice and cited to the ledger; "one URL, one id" corrected to
   "one entry per document".
3. §3: the direction claim dropped.

## What this audit did not settle

- **The four ids that disagreed with their studies** were reconciled before this read (`586b23b`): three trailing
  slashes, and `research/68000-silicon/nomenclature.md` renumbered onto the campaign's ids.
- **`research/68000-silicon/nomenclature.md` is at 24 % coverage** against the research gate's 30 %, as it was before
  this ticket; its citations are now correct, its coverage is not.

---

## Sweep — 2026-12-01 (the phase's re-read, #117)

Reader: one reader over the appendices. Scope: the `In one page` box, §1, and every paragraph the checker flagged with a reserved word.
Units read: **10** — found 8, overstated 0, wrong 2, wrong source 0, not found 0.

| # | § | the claim, as the reader wrote it | verdict |
|---|---|---|---|
| 109 | §1 ¶1 | the book cites by path or by number, "and never both in one section" | wrong |
| 115 | §4 ¶1 | Steem SSE is ids 70–72 (the last two tree paths, no URL); "Hatari's sources are ids 29–33 and 42–45"; four EmuTOS files are 65–68 | wrong |

*Each row was re-opened against the source before it was acted on. The chapter carries the fixes it earned; the three rows the sweep examined and left standing are named in `docs/handoffs/documentation-audit.md` §7.*
