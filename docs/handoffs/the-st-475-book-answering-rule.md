# #475 — the book's bus chapters still state the old answering rule

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `c574477a`; `src`/`tools`/
> `tests` untouched by this ticket (docs only: `book/`). Ticket body: #475. The ticket has no
> other brief; this file is it.

## Next ticket

**#475** is a docs correction inside `book/`: Parts 3–4 still say an answering access "waits for
the next external slot boundary", which the owner ruled and the tree corrected on 2026-12-20
(#467). The authority is `design/system-control-unit.md` §3's answer bullet and ADR 0011's dated
correction blockquote. Nothing else is open about it.

The small alternative a session may fold in the same branch: the book's gate is **red on `main`**
for a cause outside this ticket — `book/part-4/4.7-what-we-do-not-know.md` is missing register row
`C7` and the two appendices are stale (see §1). Fixing that is one row plus
`python3 book/tools/render-appendices.py`; take it or leave it, but say which in the record.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 475-book-answering-rule /opt/data/the-st-wt/475-book-answering-rule origin/main
cd /opt/data/the-st-wt/475-book-answering-rule
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
bash scripts/verify-book.sh                    # today: RED on 3 files — not this ticket's, see §1
python3 scripts/check-book-sources.py book/part-3/3.3-bus-slots-and-arbitration.md \
  book/part-3/3.4-refresh-and-dma.md book/part-4/4.2-time-and-ordering.md \
  book/part-4/4.3-how-a-chip-is-modelled.md    # the four files this ticket touches: 4/4 pass today
```

No dotnet build, no gate run: the ticket touches `book/` only. `scripts/verify-book.sh` is the
book's own gate (manifest, sources, appendices, fixtures).

## 1. What the tree hands you — re-taken on `c574477a`

**The authority (read these two first).**

- `design/system-control-unit.md` §3, the answer bullet (lines 137–147): *"An answering instant is
  one full bus cycle past the assertion, on the CPU clock's own 4-tick grid. The flip-flop is
  clocked on `ICLK8B`, whose edges are one CPU clock apart (every fourth phase), so an assertion
  on that grid is answered 16 ticks (4 clocks) later — the zero-wait cycle, whichever slot of the
  16-tick window it stood in (#467). That is ADR 0009's 'round up to 4' and the whole of the
  wait-state model: the CPU's own cycle has no slot to lose. A granted master still waits on the
  grant, and a contended slot's wait is what study §5.4's 'a slot's worth of waiting costs 250 ns
  = two clocks' still costs."* And §5's client table (line 190, CPU row): *"one full bus cycle past
  the assertion on the CPU clock's 4-tick grid — 16 ticks (4 clocks) later — then `DTACK`"*.
- `docs/adr/0011-memory-owns-the-slot.md` lines 15–28: the dated correction blockquote —
  §1's "lies on the external slot grid", §3's CPU row and Invariant 5 "read the flip-flop as
  snapping the answer to the external slot … a phase-0 answer is a legal `ICLK8B` edge too"; no
  count moves (slot arithmetic, owner equation, 4 000 deliveries / 16 000 records, the 4-word
  buffer, the three client kinds unchanged); a granted master still waits on the grant and a
  sound refill still takes the first blanking internal slot.

**The five sites the ticket quotes, at their lines today** (`git grep -n` them again — lines move):

| file:line today | the sentence |
|---|---|
| `book/part-3/3.3-bus-slots-and-arbitration.md:63–65` | "The other half of the rule is that an access which does not begin on an external slot boundary **waits** for the next one — the familiar \"round up to four\" — and that the wait is the boundary's, not a peripheral's: the controller does not care whether the internal slot it is protecting was used." |
| `book/part-3/3.3-bus-slots-and-arbitration.md:111–112` (§4, the processor client) | "its answer is the next external slot boundary, and the wait state it sees *is* that instant — there is no separate mechanism and no completion notification." |
| `book/part-3/3.4-refresh-and-dma.md:88` | "the only sign of them on the processor's side is that its own accesses never arrive before the next external slot boundary." |
| `book/part-4/4.2-time-and-ordering.md:126–128` | "it computes the answering instant: the next external slot boundary at or after the assertion, which is the machine's timetable rather than a fixed number of clocks (3.3 §2, §4)." |
| `book/part-4/4.3-how-a-chip-is-modelled.md:232–233` | "the System Control Unit … whose answer lands at the next external slot boundary (3.3 §4, ADR 0009 §1). **Its code is not this chapter's evidence.**" |

The sixth sentence the ticket asks the session to judge: `3.3` line ~68, "A ROM or cartridge
access does not go through the DRAM interface at all, so it is not aligned to the slot grid and
costs no wait state" — the model decodes ROM cycles on the same grid (design §3's bullet: the
CPU's own cycle has no slot to lose). Either correct it to match (a ROM access is a bus cycle on
the CPU's own clock grid like any other, and the DRAM interface is not in its path at all) or
leave it as a hardware claim with a label; the ticket names both, the session decides and says
why.

**The gate on `main` (`c574477a`) is RED for a cause that is not this ticket's:**

- `python3 scripts/check-book-sources.py --all` → `45/48 files pass`; the three FAILs are
  `book/appendix/B-the-unknowns.md`, `book/appendix/D-sources.md` (stale: `render-appendices.py
  --check` names them) and `book/part-4/4.7-what-we-do-not-know.md` (`register-copy: row C7 is
  open in the register and not in this section` — `design/emulator-limitations.md` row `C7` was
  added on 2026-12-26 (`93491d7f`) without its copy in 4.7).
- `scripts/verify-book.sh` ends `the book is RED` with the same three and its six fixtures all
  `ok`. `python3 scripts/generate-book-manifest.py --check` is current (44 chapters, 4
  appendices). The appendices are rendered from 4.7 and the register; adding the `C7` row to
  §4.7's 68000 table (headed `### The 68000 — `U100` (C6)` today) and running
  `python3 book/tools/render-appendices.py` should turn all three green — verify, don't assume.
- The four files this ticket edits pass the source check today (4/4).

**How the book is checked** (`scripts/check-book-sources.py`'s docstring; `book/README.md`
"How this book is sourced"): every numbered section ends with a `*Sources: …*` line; every claim's
label (`measured`/`read`/`inferred`/`ours`/`unknown`) travels; a path a chapter cites must exist;
the manifest lists the file; the reserved-word check is a warning only. `book/.audit/` holds the
second-reader copies — the ticket says not to regenerate them unless the book's own process asks.

## 2. The ticket's asks — the order to take them

1. **Correct the five sentences** to the authority's rule: an access asserted on the CPU clock's
   4-tick grid is answered one full bus cycle (16 ticks, 4 clocks) later, whichever slot of the
   window it stood in; the CPU's own cycle has no slot-lost wait state; a granted master still
   waits on the grant and a sound refill still takes the first blanking internal slot. Each
   rewritten sentence keeps its claim label (these are `measured`/`read` — the ruling was measured
   against the machine) and the section's `*Sources:*` line gains `design/system-control-unit.md`
   §3 (and §5 where the client table is cited) or ADR 0011's 2026-12-20 correction where it now
   rests on the ruling. Files: `book/part-3/3.3-…` (two sentences), `book/part-3/3.4-…`,
   `book/part-4/4.2-…`, `book/part-4/4.3-…`.
   *Witness:* `python3 scripts/check-book-sources.py <the four files>` passes; `git grep -n
   "external slot boundary" book/` shows only sentences that are true of a granted master or a
   sound refill (or none), and no sentence still calls it the CPU's own answering instant.
2. **Decide 3.3 line ~68** (the ROM sentence, above) and apply the decision.
   *Witness:* the sentence is either corrected to the grid rule or carries its label; the
   section's check passes.
3. **Optional, and only if taken: the gate's own red** — add the register's `C7` row to
   `book/part-4/4.7-what-we-do-not-know.md`'s open 68000 table (copy the register row's id,
   question, state and experiment; the heading's `(C6)` becomes `(C6, C7)`), and run
   `python3 book/tools/render-appendices.py` so `book/appendix/B-the-unknowns.md` and
   `D-sources.md` re-render. *Witness:* `bash scripts/verify-book.sh` ends `the book is green`
   (if taken) or its only FAILs are the three named above (if left).

## 3. The bar to reproduce

- `bash scripts/verify-book.sh` — `the book is green`, **or**, if the `C7` fold is left out, the
  same three FAILs as on `c574477a` and none new; the six fixture lines `ok`.
- `python3 scripts/check-book-sources.py --all` — `45/48 files pass` and no file of the four
  edited is among the FAILs; `python3 scripts/generate-book-manifest.py --check` — current.
- `src`, `tools`, `tests` unchanged: `git diff c574477a HEAD --stat -- src tools tests` empty;
  `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` equals `origin/main`'s
  (`1cfd9ee2f836…`).
- The record: `docs/handoffs/the-st-475-after-book-answering-rule.md` (commits by slice, the five
  sentences before/after, the 3.3 sentence's decision, the gate's before/after, the traps).

## 4. Traps

1. **The ruling is not "a slot's wait is gone".** A granted master (blitter, disk DMA) still
   waits on the grant and a contended slot still costs 250 ns = two clocks; only the CPU's own
   cycle lost its slot-lost wait. Rewriting a sentence to "no wait states at all" would be wrong
   — quote §3's bullet's own words.
2. **`*Sources:*` is per numbered section and a path must exist.** A new source naming ADR 0011
   is `docs/adr/0011-memory-owns-the-slot.md`; the ruling's own ticket number is not a path —
   name the design doc or the ADR, not `#467`.
3. **The labels travel.** These sentences are `measured`/`read` (the ruling came from a machine
   measurement); a paragraph built on `inferred` must say so, and `measured`/`always`/`never` in
   a section whose `*Sources:*` names no ledger id or `research/` path only warns — do not let
   the warning be your proof.
4. **The gate is red on `main` for C7 and the appendices.** A session that only runs its four
   files' check and says "green" has misread the tree. Either fold it (one row + the renderer) or
   quote the three pre-existing FAILs in the bar.
5. **`book/.audit/` is not regenerated** by a text correction — the ticket says so; a second
   reader's verdict there may now quote a corrected sentence, which is expected.
6. **`3.3` and `3.4` cite each other and §4.2/§4.3 cite `3.3 §2, §4` and `3.3 §4, ADR 0009 §1`.**
   When §2/§4 of 3.3 change, check the cross-references still name the right section number, and
   `check-book-sources.py`'s path/citation checks still pass.
7. **Line numbers in this brief were taken on `c574477a`.** `git grep -n` the quote before
   editing; a later commit may have moved it.

## 5. Reading list

- **#475** (the ticket body: the five quoted sites, the 3.3 sentence, the witnesses).
- `design/system-control-unit.md` §3 (the answer bullet, lines 137–147) and §5 (the client table,
  line 190); `docs/adr/0011-memory-owns-the-slot.md` lines 15–28 (the dated correction);
  `design/analysis-toolchain.md` where it states the answering instant, if it does.
- `book/README.md` § "How this book is sourced"; `scripts/check-book-sources.py` header (the
  checks); `scripts/verify-book.sh` (the gate and its fixtures).
- `book/part-3/3.3-bus-slots-and-arbitration.md` §2 (lines 55–75) and §4 (lines 109–118);
  `book/part-3/3.4-refresh-and-dma.md` around line 88; `book/part-4/4.2-time-and-ordering.md`
  around line 126; `book/part-4/4.3-how-a-chip-is-modelled.md` around line 232;
  `book/part-4/4.7-what-we-do-not-know.md` lines 159–170 (the 68000 table) and
  `design/emulator-limitations.md` row `C7`.
