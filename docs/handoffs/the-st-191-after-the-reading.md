# `#191` — the reading on every member: the residue's census closed, comments only

**Branch `191-the-reading-on-every-member`, nineteen commits off `6743549`: the pass's fourteen, the merge
of `#88`, `M68000.Bus.cs`'s eleven members, this record, and a second merge that takes `#101`'s brief.
Tip `3af4d3d`, gate `scripts/cpu-shape-check.sh 36e243a` on `0fa1bab`: **PASS on all five rows**
(`runs/20261211T054305Z/shape`) — and `git diff 36e243a HEAD -- src/` holds no non-comment line, so the
tree the gate measured is this tip's tree.** `M68000.Instructions.cs` is gone (`#201`) and `M68000.Bus.cs` arrived
with `#88`, so the pass is the whole of `src/TheST.Machine/Cpu/`: **467 methods, 467 carrying a quotation
and its §** — plus **86 of 147 properties**, the other 61 by the group decision below. Relative to the
tree it lands on (`36e243a`), the branch is **+1 273 / −120 lines, every one of them a `//` line**: no
code line moved.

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
| `37810ba` | **merge of `origin/main` (`#88`)** — four conflicts, one rule: the code is `#88`'s, the reading is this pass's | — |
| `0fa1bab` | `M68000.Bus.cs` — the eleven members `#88` created, on their §8.1/§8.2/§8.3 rows | 6 + 5 props |

Every commit was graded before it was made: Debug build clean, the comments-only guard empty
(`git diff -U0 -- <file> | grep -E '^[+-]' | grep -vE '^(…|---) ' | grep -vE '^[+-]\s*//'`), and
`comment-states.py --check` at **0** (13 files before the merge, 14 after it).

## 2. The census, re-taken on the tree this branch lands on

| file | methods | with a quotation + § | properties | with a quotation + § |
|---|---:|---:|---:|---:|
| `M68000.Decode.cs` | 169 | **169** | — | — |
| `M68000.Scripts.cs` | 129 | **129** | — | — |
| `M68000.ControlStores.cs` | 65 | **65** | 8 | 8 |
| `M68000.cs` | 49 | **49** | 34 | 21 |
| `M68000.Bus.cs` | 6 | **6** | 5 | 5 |
| `M68000.Exception.cs` | 13 | **13** | 3 | 3 |
| `M68000.Arbitration.cs` | 10 | **10** | 10 | 10 |
| `M68000.Emulator.cs` | 6 | **6** | 20 | 17 |
| `M68000.Pins.cs` | 5 | **5** | 65 | 20 |
| `M68000.Sequencer.cs` | 5 | **5** | 2 | 2 |
| `M68000.Conformance.cs` | 4 | **4** | — | — |
| `M68000.SingleStep.cs` | 3 | **3** | — | — |
| `M68000.Registers.cs` | 2 | **2** | — | — |
| `M68000.Clock.cs` | 1 | **1** | — | — |
| **total** | **467** | **467** | **147** | **86** |

The brief's table said 456 methods and 130 quoted, on a tree that still had `M68000.Instructions.cs`
(38 methods, 29 of them quoted). The dissolution moved nine bodies into `Scripts`; `#88` moved four of
`M68000.cs`'s into `Bus.cs`; the rest of the drift is the parser's definition — see §5.

**The properties, decided in the first commit and here.** 147 properties are members, and the rule reads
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
`BranchValue` bits, `BusPhase` and `BusAccess`'s five — carries its own quotation.

## 3. The witnesses

Parent = `36e243a`, the `#88` merge this branch lands on; branch = `3af4d3d`.

| witness | parent `36e243a` | this branch `3af4d3d` |
|---|---|---|
| `cpu-tests --corpus mame` (the gate) | 317 500 / 317 500 both columns, 127 files | **317 500 / 317 500 both columns, 127 files** |
| `--corpus clk --dir tests/680x0/full` | 864 218 / 1 000 060, exact-clock 819 372 | not re-taken: a comment cannot move a record, and `#88`'s record took it parent-against-branch; `#201`'s merged tree read the same |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| boot --frames 1400 colour (the gate's fold) | `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops | **identical** — and equal to `EXPECT_DIGEST`/`EXPECT_STREAM` |
| boot --frames 1400 mono (the gate's fold) | `b60344df…` / `b475e68b…`, desktop 776, 40 301.3 pops | **identical** — and equal to `EXPECT_MONO_*` |
| `cpu-surface` | 0 divergences | **0 divergences** |
| `comment-states --check` | 0 in 14 files | **0 in 14 files** |
| comments-only guard | — | **empty at all 16 of the pass's commits** |
| `scripts/cpu-shape-check.sh 36e243a` | — | **PASS, five rows** (§7) |

## 4. The sharpest proof

**The census is total, and the branch moved no code line on the tree it lands on.** The first says the
rule holds for every member of the directory, which is what the ticket asked; the second says the tree is
the same machine: `git diff --numstat 36e243a HEAD -- src/` reads **+1 273 / −120**, and
`| grep -vE '^[+-][[:space:]]*//'` on that diff is **empty**. The 120 deletions are the one-line summaries
that were expanded and the five splices the checker caught — never code.

Beside those, a checker the pass built at the end and should have had at the start: every `"…" (§n)` in
the fourteen files, normalised to words, searched for in the two pages' normalised text — **529
quotations, 526 found verbatim**. The three it cannot see are §8.4's hand-over line, which the page
prints inside an ASCII diagram across three rows ("finishes the current bus cycle, asserts `BG`,
three-states the bus when `BGACK` is seen"): the quotation is those rows read in their own order, and a
substring search cannot span the diagram's arrows. The check is worth keeping: it found **five splices of
mine** that no reader would have caught — a dropped "therefore", "of level" for §0.4's "at or below", a
sentence cut in the middle, two codes skipped from §8.1's function-code list, and a table cell that lost
its middle clauses.

## 5. What the pass found beside the ticket

- **The brief's 456 is a work order, not a contract, and the drift is the parser's.** Three shapes are
  not declarations and were being counted as members: a line whose `(` comes after an `=` (an
  assignment's call, `_exception = new ExceptionRequest(…)`), a line that begins `await` (a call site of
  `WriteEaCoreAsync`), and a base-constructor clause (`: base(engine, id, "CPU")`, which read as a member
  named `base`). A member's `[Conditional("DEBUG")]` attribute also sits *between* its block and its
  declaration, so the census walks past attribute lines to find the block.
- **A nested type puts eight call sites on the parser's stack.** `#88`'s `M68000.Bus.cs` holds a record
  struct; after it closes, the census still had it as the innermost type, so `BeginCycle`'s body —
  `PinsToUnit()`, `CycleBegins()`, `LatchAob(…)`, four `Write(…)`, `StrobesAsserted()` — was counted as
  eight unquoted methods. A member is declared (a modifier or a block); a call statement is neither. The
  instrument learned it; the file has eleven members, not nineteen.
- **The census counts methods and the ticket's rule does not.** 147 properties live in these files; the
  decision in §2 is the pass's, and the record states it so the next census can read the same way.
- **`M68000.Instructions.cs`'s nine dispatch members were the residue `#201` owned, and it landed them
  without doc blocks.** They are `M68000.cs`'s three and `M68000.Scripts.cs`'s eight line bodies; this
  pass wrote them.
- **`M68000.cs`'s summaries were `#195`'s, and this pass did not touch one.** Every edit there is a
  quotation inserted above the existing block — the fetch-position sentences stand byte for byte, which
  the comments-only guard proves line by line.
- **`#88`'s own new members are this rule's too.** Eleven of them, quoted in `0fa1bab` from §8.1's
  function-code table, §8.2's state rows, §8.3's CPU-space cycle and §1.4's queue — the merge is why they
  are written after it rather than transplanted: the file did not exist when the pass started.
- **A quotation's § can belong to another document.** Four files cite the *User's Manual*'s §5.2/§5.3
  beside the tutorial's §5.2/§5.3. This pass's quotations name the tutorial's or the silicon document's §
  and nothing else; where a UM section stays cited it says `M68000 UM §…`.
- **No FINDINGS row.** A comments-only tree cannot diverge from the page: where a quotation and the code
  disagreed, the code was right and the second sentence says what the code does.

## 6. The traps, as they were

1. **A one-line `<summary>x</summary>` takes the next line outside it.** Every one was expanded to
   `<summary>` / quotation / `x` / `</summary>` *before* the quotation went in.
2. **A blank line inside a doc block splits it.** `ClocksAsync`'s block has one between the summary and
   its `<param>` section, so the member's contiguous block — the one the census reads — is the paragraph
   below it; the quotation went there. Moving the blank line would have been a code line to the guard.
3. **An attribute line is part of the declaration.** `Claim`'s `[Conditional("DEBUG")]` sits under its
   block; the census steps over it.
4. **A doc block with `<param>`/`<remarks>` is not four summary lines.** Re-emitting it as one paragraph
   mangles it; the quotation goes in as the summary's first line and the rest stand.
5. **The declaration parser takes calls for declarations** — three shapes (§5), plus the nested type's
   eight; every one inflated a total until the parser learned to skip it.
6. **A quotation is checked against the page, and a splice passes the eye.** Five of the 529 were mine
   and only the normalised search found them. Run the search before writing the record, not after.
7. **A merge into a comments pass needs one rule, written down before the first conflict.** Here: *the
   code is `#88`'s, the reading is this pass's*. Four files conflicted; every resolution kept both sides'
   intent, and no code line of either side was rewritten by hand.
8. **`git commit -F` and a message with backticks:** the message files are written by `write_file`, never
   `-m` in a chained command.

## 7. The bar, as it now stands

`scripts/cpu-shape-check.sh 36e243a` on `0fa1bab`, tree clean, stamp `runs/20261211T054305Z/shape`:

| row | measured | status |
|---|---|---|
| build | child Debug + Release 0/0, parent Release built | PASS |
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| folds (colour) | `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops a frame | PASS |
| mono fold | `b60344df…` / `b475e68b…`, desktop 776, 40 301.3 pops a frame | PASS |
| G8 | parent 6.92 / 6.78 / 6.92 vs child 6.70 / 6.74 / 7.07 ms; desktop window 6.48 / 6.09 / 6.65 vs 6.23 / 6.22 / 6.63; median delta **−0.02 ms**, frames median 6.74 ms | **PASS** — inside the parent's +0.3 ms and inside 7.00 ms |
| interface | cpu-surface PASS (frozen), comment-states 0, gen.py + both variants built | PASS |

Three earlier runs of the same gate on this tree red the G8 absolute sub-row — parent 9.75 / 8.55 / 7.09
ms on the desktop window against a 7.00 ms budget, child delta −0.33 / −0.17 / −0.58 ms. The cause was
the sibling `#88` session's harness boots on the box (runs A and B) and it did not clear after
`dotnet build-server shutdown` in C; on a quiet box the same tree reads **6.4–6.7 ms** and passes. The
lesson for the next perf ticket: read G8 with `ps` first, and never take a baseline from a box that is
building a sibling worktree.

## 8. After it

- **`#101` — the peripherals' reset input — has a brief on `main`** (`the-st-101-the-reset-input.md`,
  `fad4f32`, landed while this pass was merging), and it is a *measurement first*: the line exists and has
  no receivers, and a subscriber can move the boot. That brief is the next sitting.
- **`B1` — the AU as the MUL/DIV counter, and the constants ROM** (`ConstToFtu` is already written and
  waiting). It is the internal route's next item after `C3`'s first half, and it is expressible now that
  the `FTU` (`C2`) holds the field.
- **`B2` (`AUH`/`AUL`)** follows `B1`: the 32-bit adder as two halves, a design decision rather than a
  rename.
- **`#101`** (the peripherals' `/RESET` input, the map's M block) is taken when the campaign's route says
  so, not by proximity — `#88`'s brief records the same.
- **`#93`'s documented gap** — `HALT`+`BERR` rerun mode and the double fault — is unchanged.
- The comments work that remains is `#94`'s state-line inventory (`scripts/comments-inventory.py`), a
  different rule, and its red is the handler families' ports.
