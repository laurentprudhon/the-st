# #475 — the book's bus answer: the 4-tick grid, and the gate green

**Record, 2026-12-28** (host wslc), on `475-book-answering-rule` off `origin/main` `ece14cff` (the
brief's merge; the brief's readings were taken on `c574477a`). Two commits landed before this
record: `458f5ccc` (the five sites and the sweep) and `c9aed830` (the C7 fold and the appendices).
Landed as **`99038be9`** (Merge #684, branch `926a86bf` after its `--no-ff` merge of #683); the
merged tree's `src/TheST.Machine` ls-tree sha256 is `1cfd9ee2f836…` on both sides, and its files
are the graded tree's plus #683's skill file alone.
Docs only: `src`, `tools`, `tests` untouched — `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum`
is `1cfd9ee2f836…` on both `origin/main` and the branch's tip; no dotnet build and no gate run, as
the brief directed.

**Verdict: met.** The book states the corrected answering rule everywhere the ticket named it
wrong and at three more places found by sweeping the claim; the ROM sentence was corrected rather
than labelled; and the book's gate is green — `bash scripts/verify-book.sh` ends `the book is green`
(48/48 files pass, appendices current, the six fixtures `ok`), from `45/48` and RED on `ece14cff`.

## Commits by slice

1. `458f5ccc` — *the bus answer is one full cycle on the processor's 4-tick grid.* Five book files:
   `3.3` §2 and §4, `3.4` §3, `4.2` §5 (and its "In one page"), `4.3` §5; plus `3.2` §4 and `3.3`'s
   "Where this comes from" item 7. Source lines gain `design/system-control-unit.md` §3 (and §5 where
   the client table is cited) and ADR 0011's 2026-12-20 correction.
2. `c9aed830` — *the open-rows copy catches up.* `design/emulator-limitations.md` §10 gains C7 in its
   closing-list table and the sentence's count moves 33 → 35 (P6/P7 were in the table, uncounted in
   the sentence); `4.7` prints C7, the heading reads `(C6, C7)`, the counts move by the one row (57
   questions, 35 open, two on the 68000), §3's classification becomes 8, 15, 4 and 8 with P6, P7 and
   C7 named; `B-the-unknowns.md` and `D-sources.md` re-rendered.

## The sentences, before and after

| site | before | after |
|---|---|---|
| 3.3 §2 | "an access which does not begin on an external slot boundary **waits** for the next one — the familiar "round up to four" — and that the wait is the boundary's" | the answering rule on the processor's clock: `DTACK`'s flip-flop on every fourth phase, an assertion on the 4-tick grid answered 16 ticks (four clocks) later whichever slot it stood in; measured phase-0 answer 16 ticks, not 24; grant and contended slot keep their waits |
| 3.3 §4 | "its answer is the next external slot boundary, and the wait state it sees *is* that instant" | "one full bus cycle past the assertion — 16 ticks, four clocks, on its own 4-tick grid, whichever slot of the window it asserted in — and the instant it sees *is* the cycle's whole cost" |
| 3.4 §3 | "its own accesses never arrive before the next external slot boundary" | "the internal slot they fill is never the processor's — its own accesses are answered one full bus cycle past the assertion, 16 ticks (four clocks) on its own 4-tick grid, one access per four clocks" |
| 4.2 §5 | "the next external slot boundary at or after the assertion, which is the machine's timetable rather than a fixed number of clocks" | "one full bus cycle past the assertion, on the processor clock's own 4-tick grid — 16 ticks (four clocks) later ..., whichever slot of the 16-tick window it stood in, the zero-wait cycle" |
| 4.3 §5 | "answer lands at the next external slot boundary (3.3 §4, ADR 0009 §1)" | "answer comes one full bus cycle past the assertion, 16 ticks (four clocks) on the processor clock's own 4-tick grid (3.3 §4; design §3)" |

Found beside the five and fixed in the same commit (`458f5ccc`):

- `3.2` §4: "an access that is not aligned to the grid waits for the next window" → the processor's
  access is answered one full bus cycle past the assertion on its clock's 4-tick grid (3.3 §2).
- `3.3` §4, the paragraph after the three clients: "A cycle that loses its slot waits two clocks" →
  `ICLK8B`'s edges, the processor's own cycle loses no slot, a contended slot still costs two clocks.
- `3.3` "Where this comes from" item 7 cited ADR 0009's "round up to 4 as the slot phase" without the
  correction; it now names ADR 0011's 2026-12-20 blockquote and design §3's answer bullet.
- `4.2`'s "In one page": "resumed by a subscription at a slot boundary" → "at the answering instant".

## The 3.3 §2 ROM sentence — corrected, not labelled

`3.3` line ~68 said "A ROM or cartridge access does not go through the DRAM interface at all, so it
is not aligned to the slot grid and costs no wait state". Under the corrected rule there is no slot
alignment for an access to be an exception to, and the model's decode (`SystemControlUnit.Access`)
times a ROM or cartridge cycle on the same grid as RAM. So the sentence is rewritten to match: the
DRAM interface is not in a ROM access's path, but the access is a bus cycle on the processor's clock
grid like any other, answered four clocks after assertion, and it costs no wait state — as no
processor cycle does. A hardware claim kept with a label would have left the book saying two
opposite things about the same grid.

## The gate, before and after

| reading | before (`ece14cff`) | after (`c9aed830`) |
|---|---|---|
| `bash scripts/verify-book.sh` | RED — `45/48 files pass`, FAIL `B-the-unknowns.md`, `D-sources.md` (stale) and `4.7` (`register-copy: row C7 ...`), six fixtures `ok` | `the book is green` — `48/48 files pass`, appendices current, six fixtures `ok` |
| `check-book-sources.py --all` | `45/48 files pass`, 64 warnings | `48/48 files pass`, 71 warnings (never fail) |
| `generate-book-manifest.py --check` | current (44 chapters, 4 appendices) | current (44 chapters, 4 appendices) |
| `src`/`tools`/`tests` vs `origin/main` | — | `git diff --stat` empty; `src/TheST.Machine` ls-tree sha256 `1cfd9ee2f836…` both sides |

The sharpest proof is the gate's own before/after: the three FAILs on `ece14cff` are exactly the C7
fold, and the same three files are green at `c9aed830` with no new FAIL. `book/.audit/` was not
regenerated (the ticket says not to).

## Traps that turned out real

1. **The book's open set is rendered from the register's §10 closing-list table, not from §8's rows.**
   Adding C7 to `4.7` alone left `B-the-unknowns.md` failing `register-copy: row C7 is open in the
   register and not in this section`, because `book/tools/render-appendices.py`'s `open_ids()` reads
   §10's table and C7 (added to §8 on 2026-12-10, `93491d7f`) had never joined it. A new open row
   joins §8, §10's table *and* 4.7, or the gate stays red.
2. **Grep the claim, not the brief's phrase.** `git grep "external slot boundary" book/` misses the
   same reading written "not aligned to the grid waits for the next window" (3.2 §4), "a cycle that
   loses its slot waits two clocks" (3.3 §4) and "round up to 4 as the slot phase" (3.3, where this
   comes from 7). All three were found only by grepping the claim's other words.
3. **4.7's prose counts were already internally inconsistent before this sitting** — "fifty-five"
   against 34 + 8 + 14 = 56, and §3's classification summed 32 of 34 (P6 and P7 were open rows
   uncounted there). The register's §10 sentence likewise said "thirty-three" over a 34-row table
   that already named two rows on the 68000. Corrected in `c9aed830`: register 35 (PSG pair counted),
   4.7 57 questions / 35 open, §3's buckets 8, 15, 4 and 8.
4. **`book/appendix/D-sources.md` was stale for more than this ticket** (the renderer picked up the
   K4 and M9 rows that had been edited since the last render); re-rendering fixes all at once and the
   diff is the proof.

## Beside the ticket — what else was found, and its disposition

- **Fixed in `458f5ccc`**: the three extra book sentences above (3.2 §4, 3.3 §4 paragraph, 3.3 item 7)
  and 4.2's "In one page".
- **Fixed in `c9aed830`**: the register's §10 closing list and count, and 4.7's counts and §3
  classification (needed for the optional fold to make the gate green).
- **Filed as #682**: the design docs that still state the old rule — `design/subsystems-spec.md:167`,
  `design/cpu-core.md:31, 40, 349–350`, `design/crossings.md:146, 148`, `docs/adr/0009-…:48, 57, 325`
  and `docs/adr/0005-…:155`. Out of this ticket's scope (the book), filed in the same turn.
- **Not touched**: `book/.audit/` (per the ticket), `design/system-control-unit.md`, ADR 0011 and
  `research/gstmcu-silicon-implementation.md` §5.4 (corrected by #467), ADR 0009/0005 text (their
  correction is #682's, in the ADR's blockquote shape).

## The bar as it stands (stamp: `c9aed830`, the branch tip before this record)

- `bash scripts/verify-book.sh` → `48/48 files pass`, `appendices current: A-pin-tables.md,
  B-the-unknowns.md, D-sources.md`, six fixtures `ok`, **`the book is green`**.
- `python3 scripts/check-book-sources.py --all` → `48/48 files pass (238 external citations listed,
  not resolved)`; 71 reserved-word warnings (warnings never fail).
- `python3 scripts/generate-book-manifest.py --check` → current: 44 chapters, 4 appendices.
- `git diff --stat ece14cff..c9aed830 -- src tools tests` empty; `git ls-tree -r c9aed830 --
  src/TheST.Machine | sha256sum` =
  `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9`, equal to `origin/main`'s.

## Next

No successor ticket: the brief names none ("Nothing else is open about it"), and the book's gate is
green on the branch. The residue outside this ticket is **#682** (the design docs' old-rule sweep).
