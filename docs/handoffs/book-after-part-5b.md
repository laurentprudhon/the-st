# Handoff — the book after Part 5B

**State: 34 of 44 chapters written, gate green at `ca2fc85`.** Part 5 (the 68000 as a programming manual) is complete:
5.1–5.4 closed in #114, 5.5–5.7 in #115. Working tree `/opt/data/the-st` is on `main`; if another session is in it,
take a worktree (`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`).

**Next: #116** — the four appendices, the archive move, the redirect sweep. Then #117 (the verification sweep), then
Part 6 at #118/#119. Every ticket repeats the brief's §0: post the chapter's (or the sweep's) plan as a comment and
wait for the owner's go before writing prose.

## What Part 5B shipped, and the four things it got wrong first

The second readers were worth their cost: four of the six substantive defects were in the **pictures** and the
**order of the states**, not in the prose. Read these before touching 5.5/5.6 again:

1. **The acknowledge is a four-clock read** (`S0`–`S7`, function code `111`). Only the read-modify-write is longer.
2. **One edge does three things in a read**: the falling edge entering `S7` latches the data *and* negates `AS` and the
   strobe. "Data on `S6`'s falling edge, strobes after" is wrong, and it was in the draft twice.
3. **A write's numbers**: data on the bus in `S3` (three states *earlier* than a read's `S6`), strobe at `S4` (two
   states *later* than a read's `S2`). "One state" is the error both readers caught.
4. **`VPA` replaces the termination signal, not the state sequence** — `S7` still ends the cycle; `BERR` is the only
   ending that does not. And `VPA`/`VMA` is the **MFP**'s cycle shape on this board; the PSG is selected by the
   controller's `SNDCS` on the sound bus.

## Cycle counting, in one line, because 5.7 is the chapter a reader will use

`n = 4 × (r + w) + residue`; the fetch is inside `n`; a memory row ending in `+` adds **Table 8-1's row for the
mode** — except `TAS`, whose 14 already contains the operand's read. `CLR.L (An)+` = 12 + 8 = 20. The worked loop in
5.7 §4 is **46 + 50 × N**, 246 at N = 4, and its one unmeasurable number is `DBcc`'s 14 (the gate's `DBcc` file holds
only 10s and 12s).

## The figures

`book/tools/draw-timing.py` now draws **several figures per chapter**: the nth ```grid``` pairs with the nth
```signals``` and the nth ```figure``` row, a grid may declare `—` for `window`/`slot` when the picture has no slot
structure (5.5's cycles have none), and each chapter's `MANIFEST.json` entries are **sorted** before writing (they
were appended, which reordered `book/part-3/figures/MANIFEST.json` on a redraw). 3.2's and 3.3's SVGs regenerate
byte-identically — check that after any change to the tool.

A figure must be **embedded** with `![…](figures/…svg)`: four SVGs and four MANIFEST entries with no image reference
is a defect a second reader found and the gate does not.

## Gate

```
cd /opt/data/the-st && python3 scripts/generate-book-manifest.py && scripts/verify-book.sh
```

must print *the book is green* and the five fixtures (`no-sources`, `dead-path`, `bad-structure`, `bad-citation`,
`bad-model-table`) must each fail for their own reason. A new figure needs a run of the drawing tool before the
manifest is generated, or the checker sees a figure with no entry.

## Open, and what each blocks

- **#139** — 5.3's "state" is a microcode word (two clocks) and 5.5's is half a clock; 5.3's phase is 62.5 ns and
  3.1's is 31.25. The owner must rule; 5.3 is the chapter that moves.
- **#138** — the short frame's physical write order (code writes `PCL`, `PCH`, `SR`; the die and 5.4 §3 say `PCL`,
  `SR`, `PCH`). The harness does not gate `transactions`, so `cpu-tests` cannot see it.
- **#130** — the eleven chip-level gaps the book prints, filed from 4.8's audit.
- **#78** — closed as "does not matter"; the die-versus-corpus write order stays an ADR'd open row and 5.4 sides with
  the die.

## Working rules that cost time if forgotten

- Credentials: `export GH_TOKEN=$(git remote get-url origin | sed -E 's|https://x-access-token:([^@]*)@.*|\1|')`;
  never print it. `gh` is not on `execute_code`'s PATH — use `terminal`.
- PDFs: no `pdftotext`; `pypdf` one page at a time inside `execute_code`, with `contextlib.redirect_stderr`.
- The 68000 manual is `atari-st-hardware/docs/downloads/motorola_m68000_users_manual.pdf`: Section 8 is the 16-bit
  timings, Section 7 the 68008's; the corpus's figures reproduce Section 8.
- The gate corpus is `tests/680x0/mame/` (127 × 2 500 = 317 500); the other suite (`LENGTH.md`'s 1 000 060) is the
  residue's census. A percentage from one is not a percentage of the other.
- Second readers: one per chapter, file frozen, sources and traps given by name, non-`found` rows fixed with the
  source's own words in `book/.audit/part-5/<chapter>.md`.
