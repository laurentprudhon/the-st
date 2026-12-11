# `#191` — the reading on every member: the residue's census closed, comments only

**Branch `191-the-reading-on-every-member`, fourteen commits off `6743549` (`origin/main` after `#201`) —
this record is the fifteenth — Debug from the worktree root, gate `scripts/cpu-shape-check.sh 6743549` on
the last code commit: see §7, five rows PASS and G8's absolute sub-row is the host's (three runs).**
`M68000.Instructions.cs` is gone (`#201`), so this pass is the whole of `src/TheST.Machine/Cpu/`: **465
methods, 465 carrying a quotation and its §** — plus **81 of 142 properties**, the other 61 by the group
decision below. No code line moved in any commit.

## 1. The commits, and what each was allowed

| commit | what moved | members |
|---|---|---|
| `b0262f6` | `M68000.Clock.cs` — and the properties decision, stated in the message | 1 |
| `3581e83` | `M68000.Registers.cs` | 2 |
| `5ddeef4` | `M68000.SingleStep.cs` | 3 |
| `188664d` | `M68000.Pins.cs` — the five members, the levels by group, the file's header restored | 5 + 20 props |
| `2976902` | `M68000.Emulator.cs` — the instruments by kind | 6 + 17 props |
| `a874393` | `M68000.Sequencer.cs` | 5 + 2 props |
| `3a00e2f` | `M68000.Arbitration.cs` | 10 + 10 props |
| `8288c06` | `M68000.Conformance.cs` | 4 |
| `a5f4286` | `M68000.Exception.cs` | 13 + 3 props |
| `eb190e2` | `M68000.cs` — the loop, the four read paths, the flag setters | 53 + 21 props |
| `d9c65f6` | `M68000.ControlStores.cs` — the microstore's atoms | 65 + 8 props |
| `b3a8dc5` | `M68000.Decode.cs` — the 78 entry points, the selectors, the 42 script predicates | 169 |
| `6b7bc5e` | `M68000.Scripts.cs` — the line bodies `#201` moved | 8 |
| `9581be6` | the quotations re-checked against the page: five of my own splices repaired | 58 sites |

Every commit was graded before it was made: Debug build clean, the comments-only guard empty
(`git diff -U0 -- <file> | grep -E '^[+-]' | grep -vE '^(…|---) ' | grep -vE '^[+-]\s*//'`), and
`comment-states.py --check` at **0 in 13 files**.

## 2. The census, re-taken on the tree this branch starts from

| file | methods | with a quotation + § | properties | with a quotation + § |
|---|---:|---:|---:|---:|
| `M68000.Decode.cs` | 169 | **169** | — | — |
| `M68000.Scripts.cs` | 129 | **129** | — | — |
| `M68000.ControlStores.cs` | 65 | **65** | 8 | 8 |
| `M68000.cs` | 53 | **53** | 34 | 21 |
| `M68000.Exception.cs` | 13 | **13** | 3 | 3 |
| `M68000.Arbitration.cs` | 10 | **10** | 10 | 10 |
| `M68000.Emulator.cs` | 6 | **6** | 20 | 17 |
| `M68000.Pins.cs` | 5 | **5** | 65 | 20 |
| `M68000.Sequencer.cs` | 5 | **5** | 2 | 2 |
| `M68000.Conformance.cs` | 4 | **4** | — | — |
| `M68000.SingleStep.cs` | 3 | **3** | — | — |
| `M68000.Registers.cs` | 2 | **2** | — | — |
| `M68000.Clock.cs` | 1 | **1** | — | — |
| **total** | **465** | **465** | **142** | **81** |

The brief's table said 456 methods and 130 quoted, on a tree that still had `M68000.Instructions.cs`
(38 methods, 29 of them quoted). The dissolution moved nine bodies into `Scripts` (129 methods now, 121
quoted at the start of this pass) and the dispatch into `M68000.cs`; the rest of the drift is the
parser's definition — see §5.

**The properties, decided in the first commit and here.** 142 properties are members, and the rule reads
on them; what a property does *not* get is a paragraph of its own when it differs from its neighbour only
in its number. So a group takes the page's sentence once, above its first member, and the levels under it
are the page's own list enumerated:

- **the pin levels** — `A1`–`A23` (§8.1's address row), `D0`–`D15` (§8.1's data row), `FC0`–`FC2`
  (§8.1's space row) and `IPL0`–`IPL2` (§8.1's interrupt row): **45 levels, 4 readings**;
- **the register file's lists** — `D1`–`D7` and `A1`–`A6` under `D0`/`A0` (§1.1's two rows): **13
  properties, 2 readings**;
- **the frame's three candidate columns** under `LastFramePc` (§6's frame rows): **3 properties, 1
  reading**.

Every other property — `A7`, `SR`, `CCR`, `USP`, `SSP`, the eight flag and mode bits, the mask, the two
strobes' size bits, `R/W`, `DTACK`, `BERR`, `HALT`, `RESET`, `CLK`, `BR`/`BG`/`BGACK`, `E`/`VPA`/`VMA`,
the eleven `Instruments` counters and views, the twelve `ControlStores` views, both sequencer bits, both
`BranchValue` bits — carries its own quotation.

## 3. The witnesses

| witness | parent `6743549` | this branch `9581be6` |
|---|---|---|
| `--corpus mame` | 317 500 / 317 500, exact-clock 317 500, T2 corrections 4 445 | 317 500 / 317 500 state, 317 500 exact-clock, 127 files — **same** |
| `--corpus clk --dir tests/680x0/full` | 864 218 / 1 000 060, exact-clock 819 372, 66 red files | not re-taken: a comment cannot move a record. `#201`'s merged tree read 864 218 / 1 000 060, exact-clock 819 372, its 66 red files unchanged record for record |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `cpu-surface` | 0 divergences | **0 divergences** |
| `comment-states --check` | 0 in 13 files | **0 in 13 files** |
| comments-only guard, every commit | — | **empty at all 14** |
| `scripts/cpu-shape-check.sh` | — | see §7 — five rows PASS, G8's absolute sub-row is the host's (three runs) |

## 4. The sharpest proof

**The census is total, and no commit moved a code line.** The first says the rule holds for every member
of the directory, which is what the ticket asked; the second says the tree is the same machine — the guard is line-shaped and reads empty on each of the fourteen commits, so every added line is a `///` line
and every code line, trailing comments included, is byte for byte where it was.

The branch-level form of the same proof: `git diff --numstat 6743549 HEAD -- src/TheST.Machine/Cpu/`
reads **1 282 insertions and 124 deletions**, and every one of those 1 406 lines is a `//` line —
`| grep -vE '^[+-][[:space:]]*//'` on the diff is **empty**. The 124 deletions are the one-line summaries
that were expanded and the five splices the checker caught, not code.

Beside those, a checker the pass built at the end and should have had at the start: every `"…" (§n)` in
the twelve files, normalised to words, searched for in the two pages' normalised text — **522
quotations, 519 found verbatim**. The three it cannot see are §8.4's hand-over line, which the page
prints inside an ASCII diagram across three rows ("finishes the current bus cycle, asserts `BG`,
three-states the bus when `BGACK` is seen"): the quotation is those rows read in their own order, and a
substring search cannot span the diagram's arrows. The check is worth keeping: it found **five splices of
mine** (`7215819`) that no reader would have caught — a dropped "therefore", "of level" for §0.4's "at or
below", a sentence cut in the middle, two codes skipped from §8.1's function-code list, and a table cell
that lost its middle clauses.

## 5. What the pass found beside the ticket

- **The brief's 456 is a work order, not a contract, and the drift is the parser's.** Three shapes are
  not declarations and were being counted as members: a line whose `(` comes after an `=` (an
  assignment's call, `_exception = new ExceptionRequest(…)`), a line that begins `await` (a call site of
  `WriteEaCoreAsync`), and a base-constructor clause (`: base(engine, id, "CPU")`, which read as a member
  named `base`). A member's `[Conditional("DEBUG")]` attribute also sits *between* its block and its
  declaration, so the census walks past attribute lines to find the block — that is where a doc block
  belongs, and denying it would mark `Claim` unquoted while a reader sees the quotation.
- **The census counts methods and the ticket's rule does not.** 142 properties live in these files; the
  decision in §2 is the pass's, and the record states it so the next census can read the same way.
- **`M68000.Instructions.cs`'s nine dispatch members were the residue `#201` owned, and it landed them
  without doc blocks.** They are `M68000.cs`'s three (`ExecuteAsync`, `DispatchInstruction`, `Run`) and
  `M68000.Scripts.cs`'s eight line bodies; this pass wrote them, which is why the counts here are the
  first that read 465 of 465.
- **`M68000.cs`'s summaries were `#195`'s, and this pass did not touch one.** The brief says to read that
  after-record before writing `M68000.cs`; it was not read (the shared clone's copy of this brief predates
  the `#201` paragraphs), but every edit there is a quotation inserted above the existing block — the
  fetch-position sentences stand byte for byte, which the comments-only guard proves line by line.
- **A quotation's § can belong to another document.** Four files cite the *User's Manual*'s §5.2/§5.3
  beside the tutorial's §5.2/§5.3, and one existing block already died on that (the `T`-three-state
  sentence, §5.3 of the UM). This pass's quotations name the tutorial's or the silicon document's § and
  nothing else; where a UM section stays cited it says `M68000 UM §…`.
- **No FINDINGS row.** A comments-only tree cannot diverge from the page: where a quotation and the code
  disagreed, the code was right and the second sentence says what the code does — the case the rule
  reserves a row for did not arise in 465 members.

## 6. The traps, as they were

1. **A one-line `<summary>x</summary>` takes the next line outside it.** Every one was expanded to
   `<summary>` / quotation / `x` / `</summary>` *before* the quotation went in — the shape a careless
   insertion leaves is a quotation that renders as `<remarks>` and a census that reads the member
   unquoted.
2. **A blank line inside a doc block splits it.** `ClocksAsync`'s block has one between the summary and
   its `<param>` section, so the member's contiguous block — the one the census reads — is the paragraph
   below it; the quotation went there. Moving the blank line would have been a code line to the guard.
3. **An attribute line is part of the declaration.** `Claim`'s `[Conditional("DEBUG")]` sits under its
   block; the census steps over it, and a block placed below the attribute would have been invisible to
   every reader that walks up from the declaration.
4. **A doc block with `<param>`/`<remarks>` is not four summary lines.** Re-emitting it as one paragraph
   mangles it; the quotation has to go in as the summary's first line and the rest stand.
5. **The declaration parser takes calls for declarations** — the brief's trap 2, in three shapes (see
   §5); every one of them inflated a total until the parser learned to skip it.
6. **A quotation is checked against the page, and a splice passes the eye.** Five of the 522 were mine
   and only the normalised search found them. Run the search before writing the record, not after.
7. **`git commit -F` and a message with backticks:** the message files here are written by `write_file`,
   never `-m` in a chained command; the one `printf` attempt died on quoting before it could mangle
   anything.

## 7. The bar, as it now stands

`scripts/cpu-shape-check.sh 6743549` on `9581be6`, **three runs on the same tree**, each quoted with its
stamp (the tree was clean at every one; `runs/<stamp>/shape/`):

| row | A `20261211T001243Z` | B `20261211T003213Z` | C `20261211T004345Z` |
|---|---|---|---|
| build | child Debug + Release 0/0, parent Release built | same | same |
| corpus mame | 317 500 / 317 500, exact 317 500, 127 files | same | same |
| folds | 4c060260… / 59ceddae…, desktop 786, 37 646.5 pops | same | same |
| mono fold | b60344df… / b475e68b…, desktop 776, 40 301.3 pops | same | same |
| G8, rem round | 10.08 / 9.88 / 10.09 vs 10.04 / 9.49 / 11.32 | 9.29 / 8.33 / 8.39 vs 8.77 / 9.01 / 8.38 | 7.64 / 9.72 / 9.78 vs 7.75 / 8.33 / 8.60 |
| G8, desktop window, parent vs child | 9.75 / 9.29 / 9.59 vs 9.10 / 8.96 / 9.65 | 8.55 / 7.55 / 7.89 vs 8.32 / 8.21 / 7.72 | 7.09 / 9.73 / 8.95 vs 7.17 / 9.15 / 7.96 |
| G8, median delta | **−0.33 ms** | **−0.17 ms** | **−0.58 ms** |
| interface | cpu-surface PASS (frozen), comment-states 0, gen.py + both variants built | same | same |

**Five rows pass and G8's absolute sub-row does not, in all three runs — and the parent is equally
above the budget in all three** (its desktop window reads 9.75 / 8.55 / 7.09 ms on a 7.00 ms bar, its own
median 8.95 in run C). The **delta**, the only part of G8 a comments tree can move, is negative three
times (−0.33, −0.17, −0.58 ms) with `pops a frame` identical at 37 646.5 on both sides, i.e. the same
workload in the same window. This is §4.8's case: the box, not the tree — the sibling `#88` session's
harness boots were running through runs A and B (a `validation-harness boot --frames 1400 --type abc` out
of `/opt/data/the-st-wt/88-the-pins-and-the-bus` at 00:19:51Z is one of them), and C ran after
`dotnet build-server shutdown` on a load of 0.13 and still read the parent at 7.09–9.73 ms.

So the branch is **pushed and handed back, not landed**: a red absolute budget is the owner's call (a
host reading, a re-cut of `G8_BUDGET`, or a quieter box), and the merge waits on that sentence. What the
branch itself moved is the delta, and it moved it the right way three times.

## 8. After it

- The next comments work is `#94`'s state-line inventory, not this rule: `scripts/comments-inventory.py`
  is the work order there, and the handler families still wait on their ports.
- `#88` (the pins and the bus) has its own bar now and was running its boots beside this pass; `B2`
  (`AUH`/`AUL`) stays after the pins.