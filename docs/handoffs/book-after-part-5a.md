# Session brief — the book after Part 5A (5.1–5.4), and what Part 5B inherits

Written 2026-11-29, after Part 5A shipped at `2af0bb6`. Read it with `docs/handoffs/documentation-phase.md` §3 and the
skill `the-st-research-studies` (`references/book-chapter.md`) open; this brief carries only what changed.

## State

- Repo `/opt/data/the-st` (shared tree) at **`4c342d1`** = `origin/main`, `git status --short` empty. (`2af0bb6`
  shipped Part 5A; the commit after it is the skills reconcile, `book/` unchanged.) Work in a
  worktree (`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`).
- Book: **31 of 44 chapters written**, gate green (`scripts/verify-book.sh` → "the book is green", 31/31, five
  fixtures still failing for their own reason). Part 4 is complete; **Part 5 is 4 of 7**.
- Part 5A shipped: `book/part-5/5.1-the-programming-model.md` (236 lines, 7 sections),
  `5.2-the-instruction-set.md` (307, 77 rows), `5.3-instruction-scripts.md` (283, 77 walk rows, one figure),
  `5.4-exceptions-and-interrupts.md` (231, one figure); audits in `book/.audit/part-5/` — **119 rows: 54 found, 27
  overstated, 21 not found, 17 wrong source, none outstanding**.
- **#114 CLOSED** (resolution comment `7263230698`). The same note is on #115 (Part 5B). #138 filed for the frame's
  write order in the code.

## What this part changed outside its four chapters, and must not be undone

- **The timing section changed.** The ST is the 16-bit part, so M68000UM **Section 8** (Tables 8-1…8-14) is this
  machine's; Section 7 is the MC68008's. `design/cpu-core.md` §8 and ADR 0009 carry dated corrections, and the three
  exception totals the design quoted are **44/34/50**, not 72/62/94. `tests/680x0/LENGTH.md` §4 now prints `RESET`
  as **132** (three places, dated); Table 8-12 says 132 and so do the records.
- **`atari-st-hardware/cpu/02-mc68000-tutorial.md` carries dated corrections** to four things: the mask is bits
  **10–8** (not 12–10), the reserved bits are 14, 12, 11, 7–5, `MOVE to SR` **is** privileged (`MOVE from SR` is
  not), and the exception groups are the manual's (0 = reset/address/bus error; 1 = trace/interrupt/illegal/
  privilege; 2 = TRAP/TRAPV/CHK/divide), with the frame's push order `PCL`, `SR`, `PCH`. It is the page ADR 0015
  sends a reader to.
- **`tests/680x0/CONFORMANCE.md` does not exist.** The corpus's record is `README.md`, `LENGTH.md`, `FINDINGS.md`,
  `PLACEMENT.md`; the brief, the two handoffs and both tickets now say so.
- **`book/tools/draw-blocks.py`'s `sequence` layout gained the two figures' cells** (`ird`/`sequence`/`datapath`/
  `bank`/`eu`, and `sr_copy`/`pcl`/`iack`/`sr_write`/`pch`/`vector_read`). A new `sequence` figure adds its own
  cells there or the script exits with "no layout cell".

## The rulings that now decide arguments (owner, 2026-11-29, on the plan comment `7253400856`)

1. **5.2's rows are families, not corpus files**: 77 rows (76 families + `ILLEGAL`, which no file carries), the
   three sizes in one cell.
2. **One clock a row**, from the records that did not fault; the operand forms and the loops are 5.7's.
3. **The walk's rows are families**, and a loop prints its body, its per-iteration cost and its formula.
4. **The die's register count** (21 × 32 + 10 × 16) is 5.1's first deep dive.
5. **Section 8's figures**, and the older documents are corrected in place rather than argued with in prose.

And the rulings the part then had to sharpen against the record: the mask's bits, the privilege of `MOVE to SR`, the
byte step on `A7` only, and `CMP.l`'s six clocks — all in the plan comment's `As written` block, because the next
session quotes the plan.

## Next ticket — #115, Part 5B: `5.5`–`5.7`

- Sources: `research/m68000-silicon-implementation.md` §6.1 (both clock edges, the four-state bus cycle, the wait
  state), ADR 0009 §3, `design/cpu-core.md` §1 (the bus cycle and the four clock periods), `design/cpu-silicon.md` §5,
  `tests/680x0/README.md` and `LENGTH.md`, `FINDINGS.md`.
- **5.5 draws the four cycles and does not re-tell the entry**: 5.4 §3 owns the frame's word order and the
  acknowledge's place in it; 2.3 owns the board's bus; 3.3 owns the slot schedule.
- **5.7 explains the counting rules**, not the microroutine: `4 × bus + 2 × idle` is 5.3 §1's, the five loops are 5.3
  §5's, and the taken branch's +2 and the prefetch's placement are the rules a reader applies to a routine.
- **5.6's diagrams are generated** by `book/tools/draw-timing.py` from tables in the chapter, each declaring its
  evidence; the tool's audit is fatal on an edge off the phase grid.

## The open items, in the order they will bite

1. **#116's Appendix B** — the register is its source; check 7 is ready and header-triggered; B must not carry a
   `state` column of register words.
2. **#130's eleven chip-level gaps** are still `declared: code to follow` in 4.5/4.6, and #125/#127 own the disk's.
3. **The register's 32 open rows** cannot be closed in this tree; **C1** and **C2** are the two the 68000 chapters
   name (`ours` and `read`), and nothing in Part 5 settles them.
4. **#138** — the model's short-frame write order is `PCL`, `PCH`, `SR` against the corpus's `PCL`, `SR`, `PCH`; the
   gate cannot see it because `transactions` is not graded.
5. **5.2's and 5.4's `path:line` coordinates rot**: `src/` is on the gate's external list, so a moved member breaks a
   coordinate silently. Re-extract them whenever a chip or the core moves.

## Commands

```sh
python3 scripts/generate-book-manifest.py     # before the gate, not after
scripts/verify-book.sh                        # whole book: manifest, seven checks, five fixtures
scripts/verify-book.sh book/part-5/5.5-*.md   # one chapter (does not prove the manifest)
python3 book/tools/draw-blocks.py book/part-5/5.5-*.md   # a figure, and it prints what it drew
```

Push under the rebase loop (`git push origin HEAD:main`, `git fetch && GIT_EDITOR=true git rebase origin/main`), then
fast-forward the shared tree and assert `git rev-parse HEAD origin/main` prints one sha.

## Traps

- **The manual prints its timing tables twice.** Section 8 is the MC68000's 16-bit mode (this machine); Section 7 is
  "the MC68008 and MC68HC001/MC68EC000 in 8-bit mode". A `7-x` number is a wrong citation even when the file is right.
  Table 8-4's `**` footnote (long ALU forms: 6 clocks, 8 when the source is a register or an immediate) is where the
  most "the manual says 6" disagreements come from, and `CMP`'s long row has no such footnote.
- **The die's microcode outranks the manual's prose on a privilege question.** §6.3.7's "(68010 only)" marks both
  `MOVE` forms; the script for `MOVE to SR` tests `SR_S` and the corpus traps 1 290 user-mode records at vector 8.
  `scripts/microcode-walk.py --op 46c0` against `--op 40c0` is the two-minute check.
- **A corpus percentage is that corpus's.** `LENGTH.md` §2's 19.5 % is CLK's 1 000 060 records; the gate's 317 500
  carries 76 960 exceptions (24.24 %). Recount on the set the sentence names.
- **A record that took an exception carries the entry's clocks.** The clock columns in 5.2 are computed from the
  records that did not fault, and `TRAP`, a taken `TRAPV` and the two line traps are the four families that take one
  by definition.
- **The walk's footer count is not the clock count**: `microcode-walk.py` counts the odd-address abort charge as an
  extra access, so a NOP prints 2 bus accesses where the record is 4 clocks. Strip the `if(m_aob & 1)` blocks before
  adding `4 × bus + 2 × idle`.
- **The second read is not optional**: one reader per chapter, one row per paragraph, the file frozen while it runs,
  the source's own words in every non-`found` note. `templates/second-reader-brief.md` is the brief, and a reader
  misreads sections as readily as claims — open every `§` it names.

## First three moves

1. Read this brief, #114's resolution comment, #115's body (it carries a dated correction) and the note on it, then
   5.4 §3 and §4 (what 5.5 must not re-tell) and `design/cpu-core.md` §1.
2. Read the 68000 study §6.1, ADR 0009 §3, `FINDINGS.md`'s placement rows and `LENGTH.md` §5, and mine 5.5–5.7's
   chapter rows against what they carry — including which signal edges are `documented` and which are the reference
   cores'.
3. Post the plan as **one** comment on #115, with the splits (2.3's bus, 3.3's slots, 5.4's entry, 5.3's arithmetic)
   and three or four questions — and wait. Nothing is written on an unvalidated plan.