# #682 — the design docs' old answer rule: rewritten in place, the ADRs by blockquote

**Record, 2026-12-28** (host wslc), branch `682-old-answer-rule-in-design` off `origin/main`
`8a95fcc6` (PR #688's merge of the #331/#283/#65 briefs), base reading: `verify-book.sh` green
(48/48) and the old rule at 17 hits over the five files (not the brief's 13 — a `grep -c` per file,
4 / 3 / 1 / 6 / 3). One docs commit before this record: `c43b9688` (five files, 45 insertions,
9 deletions). Landed as **`12b45bf8`** (Merge #689); the merged tree's `src/TheST.Machine`
ls-tree sha256 is `1cfd9ee2f836…` on both sides, and its files are the graded tree's plus this
record's docs commit alone. No code: `git ls-tree -r c43b9688 -- src/TheST.Machine | sha256sum` =
`1cfd9ee2f836…`, same on `origin/main`; `git diff --stat origin/main..c43b9688 -- src tools tests`
empty; no dotnet build or gate run.

**Verdict: met.** The eight rows the ticket lists are corrected: the four design sentences in
place, the two ADRs by a dated correction blockquote at the head each (decision text kept). No
sentence outside an ADR's own decision text or a blockquote still reads the answer as snapping to
the external slot.

## The sites, before and after

| file | before | after |
|---|---|---|
| `design/subsystems-spec.md` §4 item 6 | "the CPU/DMA answered at the next external slot" | "the CPU answered one full bus cycle past the assertion on its clock's 4-tick grid, with a granted master served on the external slots it holds (ADR 0011's 2026-12-20 correction)" |
| `design/cpu-core.md` §1 step 2 | "the System Control Unit chooses the instant from its slot schedule" | "the System Control Unit chooses the instant: one full bus cycle past the assertion, on the CPU clock's own 4-tick grid" |
| `design/cpu-core.md` §1 wait-state paragraph | "the \"round up to 4 clocks\" rule is the System Control Unit's slot phase and is invisible here" | "the System Control Unit's own timetable — 16 ticks (four clocks) past an assertion on the processor clock's 4-tick grid — and is invisible here" |
| `design/cpu-core.md` Consequences #20 | "chooses `t_answer` from its slot schedule … The 4-clock cycle is a minimum, not a constant (slot phase, overscan, bus grant)" | "chooses `t_answer` one full bus cycle past the assertion on the CPU clock's 4-tick grid … the 4-clock cycle is the zero-wait answer; a granted master's hold is what stretches it (the overscan stretch is a recorded fidelity gap, not a modelled wait)" |
| `design/crossings.md` §3 `AS` row | "bounded by the System Control Unit's slot schedule" | "bounded by the System Control Unit's answer one full bus cycle past the assertion on the processor clock's 4-tick grid" |
| `design/crossings.md` §3 `DTACK` row | "computed from the slot schedule" | "computed on the processor clock's 4-tick grid" |
| `docs/adr/0009-…` lines 48, 57, 325 | decision text ("from its own slot schedule", "slot phase", "chooses `t_answer` from its slot schedule") | text kept; a dated correction blockquote after the Status lines quotes the three sentences, points at ADR 0011's 2026-12-20 blockquote and design §3/§5, and names what did not move (the two records, the release record, the three nested machines, the instruction-cost formula, `t_answer − t_assert`) |
| `docs/adr/0005-…` line 155 | "the cycle's *minimum*, with the answer instant (slot phase, overscan, bus grant) deciding the actual value" | text kept; a dated correction blockquote after the Status line quotes it, notes overscan is a fidelity gap (ADR 0011 §2 point 3), points at ADR 0011's correction and design §3/§5, and names what did not move (the uniformity argument, the bill, the leaf's boundary, the wire rules, the slot schedule as the chip's own timetable) |

## The witness, taken

`grep -rn -E "next external slot|external slot boundary|slot schedule|slot phase" design/
docs/ research/ --include='*.md'` (handoffs excluded) after `c43b9688` leaves:

- the deadline names — `design/system-control-unit.md:326`, `design/scheduler.md:207`, `docs/adr/0008:142, 273`
  (the deadline list is unchanged; a deadline is not an answering instant);
- the chip's own timetable — `design/crossings.md:313` ("the slot scheduler" among the GSTMCU's
  blocks), ADR 0005's `:100, :183, :187` (the slot schedule as the memory chip's clock),
  `research/suspension-cost.md:208`, `research/archive/ste-study-transcript.md:1602`;
- ADR 0003 §…:179 and ADR 0007 `:6, :107` — "the slot phase" as a same-instant *arbitration* notion
  (`IPL` resolver, tristate conflict, the slot phase), not the answering rule;
- ADR 0011's own decision text (`:7, :54, :84, :128, :194, :266`) and its 2026-12-20 blockquote
  (`:17, :18`), which #467 corrected and which stays as written;
- the two new blockquotes in ADR 0009 (`:17–19`) and ADR 0005 (`:14–15, :24`), which quote the retired
  wording and name it as retired.

No unquoted design or ADR sentence reads the answer as snapping to the external slot. The book
(`verify-book.sh`) is unmoved and was not edited: `the book is green`, `48/48 files pass`,
appendices current, six fixtures `ok`; `check-book-sources.py --all` `48/48` (71 warnings — already
so at `8a95fcc6`); `generate-book-manifest.py --check` current (44 chapters, 4 appendices).

## The brief's own defects, corrected here

1. The brief's §0 says "today: 13 hits"; the count on `8a95fcc6` is 17 (4 + 3 + 1 + 6 + 3).
2. The brief places `design/subsystems-spec.md`'s item 6 in §3; it is §4 ("Corrections and open
   points").
3. The brief's witness "`git grep -n "slot phase" design/ docs/adr/` is empty" cannot hold while
   the ADRs keep their text: it is non-empty by design (ADR 0009's decision text, ADR 0005's
   2026-11-07 revision, the two new blockquotes quoting them, ADR 0003/0007's arbitration notion).
   The witness that holds is the one above — every remaining hit is a deadline, the chip's own
   timetable, an arbitration notion, or quoted decision text.

## Traps that turned out real

1. **The ADRs keep their text, so the grep can never go empty** — a witness written as "the phrase
   greps to nothing" is false by construction when the fix is a blockquote. Grade the *unquoted*
   sentences, or name each surviving class.
2. **`design/cpu-core.md` had the old rule in four places, not the three the ticket listed**
   (step 2, the wait-state paragraph, Consequences #20's two clauses): grepping the file and reading
   each hit, rather than patching the listed lines, is what caught the first one.

## The bar as it stands (stamp: `c43b9688`, before this record)

- `bash scripts/verify-book.sh` → `48/48 files pass`, appendices current, six fixtures `ok`,
  `the book is green`.
- `python3 scripts/check-book-sources.py --all` → `48/48 files pass`; 71 reserved-word warnings
  (never fail); `generate-book-manifest.py --check` current: 44 chapters, 4 appendices.
- `git diff --stat 8a95fcc6..c43b9688 -- src tools tests` empty; `src/TheST.Machine` ls-tree sha256
  `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9` on both sides.

## Beside the ticket

Nothing else found: the sweep over `design/`, `docs/`, `research/` for the five wordings shows only
the classes named above, and the book was corrected by #475. No residue ticket filed. The next
ticket is the owner's to name — the brief named none beyond #682.
