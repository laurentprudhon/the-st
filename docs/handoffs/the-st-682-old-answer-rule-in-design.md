# #682 — closing state: the design docs state the answer on the CPU clock's 4-tick grid

> **Executed and closed 2026-12-28** on `origin/main` **`12b45bf8`** (the merge of PR #689), branch
> `682-old-answer-rule-in-design` off `8a95fcc6` (PR #688's merge of the #331/#283/#65 briefs), host
> wslc; commits `c43b9688` (the eight rows) and `f058c989` (the record). Every count below was
> re-taken on `c43b9688`. This file was the brief and is now the closing state; the record is
> `the-st-682-after-old-answer-rule-in-design.md`, and the record and this file landed in PR #689
> above `c43b9688`. **#682 is done.**

**In one paragraph.** The eight rows the ticket named are corrected: the four design sentences in
place (`design/subsystems-spec.md` §4 item 6; `design/cpu-core.md` §1 step 2, the wait-state
paragraph and Consequences #20; `design/crossings.md` §3's `AS` and `DTACK` basis cells) and the
two ADRs by a dated correction blockquote at the head each, right after their Status lines (ADR
0009's three sentences; ADR 0005's 2026-11-07 revision), decision text kept — the house shape. The
rule they now carry is `design/system-control-unit.md` §3's answer bullet and ADR 0011's 2026-12-20
correction: one full bus cycle past the assertion on the CPU clock's own 4-tick grid — 16 ticks
(4 clocks) later for an assertion on that grid, whichever slot of the 16-tick window it stood in;
the CPU's own cycle has no slot-lost wait state; a granted master still waits on the grant and a
contended slot still costs 250 ns (two clocks); overscan is a recorded fidelity gap (ADR 0011 §2
point 3), not a modelled wait. No count, rate, delivery or record figure moved, and the book was
not edited (`verify-book.sh` stayed green at 48/48).

## 1. what the tree hands you (re-taken on `c43b9688`)

- **The design sentences are rewritten in place; the ADRs quote and retire their wording.** The
  grep for the old rule's wordings (`next external slot|external slot boundary|slot schedule|slot
  phase` over `design/ docs/ research/`, handoffs excluded) leaves only the deadline names
  (`design/system-control-unit.md:326`, `design/scheduler.md:207`, ADR 0008 `:142, :273`), the chip's
  own timetable (`design/crossings.md:313`, ADR 0005 `:100, :183, :187`, two research notes),
  ADR 0003/0007's "slot phase" as a same-instant arbitration notion, ADR 0011's decision text and
  its 2026-12-20 blockquote, and the two new blockquotes in ADR 0009 and ADR 0005 quoting the
  retired wording.
- **Book unmoved:** `bash scripts/verify-book.sh` → `the book is green` (`48/48 files pass`,
  appendices current, six fixtures `ok`); `check-book-sources.py --all` `48/48` (71 warnings);
  `generate-book-manifest.py --check` current (44 chapters, 4 appendices).
- **Code untouched:** `git diff --stat 8a95fcc6..c43b9688 -- src tools tests` empty;
  `git ls-tree -r c43b9688 -- src/TheST.Machine | sha256sum` =
  `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9` on both sides.
- **The brief's own three defects** (13 vs 17 hits; subsystems-spec §4 not §3; the "slot phase
  greps empty" witness impossible while ADRs keep their text) are recorded in the record and
  corrected here.

## 2. residue (not #682's)

- None from this sweep: no design or ADR sentence outside quoted decision text still states the old
  rule, and no ticket was filed from it.
- The next sittings are the three briefs `main` carries above `bb719785`, in the owner's order:
  `the-st-331-disk-anytime.md`, `the-st-283-blitter-nfsr-hatari.md`, `the-st-65-measures-refresh.md`.

## 3. reading list

- `docs/handoffs/the-st-682-after-old-answer-rule-in-design.md` — the record: the eight before/after
  rows, the witness taken, the two traps.
- `design/system-control-unit.md` §3 (the answer bullet) and §5 (the client table);
  `docs/adr/0011-memory-owns-the-slot.md` lines 15–30 (the 2026-12-20 correction).
- `#475` and its record `docs/handoffs/the-st-475-after-book-answering-rule.md` (the book's half of
  the same correction).
