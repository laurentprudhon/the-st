# #94 after the twelve one-shape families: the pass has no shape left, and two ports changed the machine

Written 2026-12-01 UTC, at the end of the session that ported the inventory's last twelve shapes. Every
number below is measured on this host. The method is `references/comments-pass.md` in the skill; the
ledger is `references/port-progress.md` §6.

## 0. Where the tree is

```bash
cd /opt/data/the-st-states          # the worktree; /opt/data/the-st is another session's checkout
git log --oneline -4                # the three commits, on top of origin/main's 9383989
git status --short                  # clean
```

The code commit is the batch's code, the second its record, the third this file. **None is pushed**:
the folds moved (below) and the pair is the owner's to bless, so the commits stay local until he does —
rows 83–85's sequence. The branch is **rebased onto `origin/main`** (`9383989`, which carries `#135`'s
SCU payload and its own re-bless), and the pair below was **re-measured there**: a bless names a tree,
so a pair measured before a rebase is not the pair that pushes.

| commit | what |
|---|---|
| `script(#94)` | twelve methods, ten `IsScripted*` predicates, the handlers deleted, the table relabelled |
| `docs(#94)` | FINDINGS row 88, `design/cpu-scripts.md`'s twelve rows, both skill copies |

## 1. What landed — the tenth to twenty-first ports

Twelve methods, and the pass has no shape left that waits on a port: `MoveQuickAsync`, `SwapAsync`,
`ExtendLongAsync`, `LinkAsync`, `MoveToUserStackAsync`, `MoveFromUserStackAsync`, `StopAsync`,
`ReturnFromSubroutineAsync`, `ReturnFromInterruptAsync` (one method for `RTE` **and** `RTR`, whose
`rte_df`/`rtr_df` are the same four states), `TrapOnOverflowAsync` and `DecrementAndBranchAsync`.

All twelve files were 2 500 / 2 500 state **and** exact-clock before the port, and all twelve still are;
the whole MAME corpus stayed **317 500 / 317 500** on both columns with 127 files. So the batch is §5's
name-only work — except in two places, and those two moved the machine.

- **`STOP`'s status word is a queue word.** `stop1` takes it out of the decoder's queue
  (`m_ftu = m_dbin`) and `aaa01` loads it: 2 + 2 clocks and **no bus cycle** — the record is `[n 4]`.
  The handler's `FetchAsync` refilled the slot behind the head for an instruction that never consumes
  it, so 1 230 records had one bus cycle more than the reference. The clock column agreed at 4 either
  way, which is why nothing ever saw it; `--trace` on `STOP #1` now reads the reference's order.
- **`DBcc`'s counter-expired arm is 14 clocks with a wasted read.** `dbcc3` reads the target *before*
  it tests the decremented counter, so the expired path is that read, `dbcc5`'s read of the
  displacement word, then `dbcc4`/`roaw2`'s read at the target's second word. The handler charged 12.
  **No corpus record can see it** (the file's 2 500 counters start at 40) and the boot's `dbra` exits
  are exactly this path. The second implementation in the tree settles it: `Steem SSE`'s table
  (`steemsse-V4.2.0_R10/steem/cpu_op.cpp`, `m68k_dbra`) reads `counter exp 14(3/0)` — "fetch useless
  operand" — and so does the M68000UM.

Three placements the handlers did not have: `LINK`'s register commits at `link3` **before** the first
store and its stack pointer at `mmiw2` **after** both; `STOP`'s queue pop; `DBcc`'s expired arm.

Two divergences recorded, not fixed:

1. **`TRAPV`'s `trpv3` read is not issued.** `EnterExceptionAsync` charges the entry's `n 4` where the
   listing spends that read; both are 4 clocks, all 1 250 trap records are exact on both columns, and
   the record's *first* transaction is the read — so the trace still differs there and the clock column
   never will. If it is to be modelled, the read's address is the open question (see §4).
2. **`DBcc` carries the batch's one order-test finding**: the ROM prints `dbcc6`/`bbci3` (the
   true-condition arm) *between* `dbcc3` and `dbcc4`, and no C# layout satisfies that and the code's.
   That is the `MUL`/`DIV` class, filed not fixed.

## 2. The measurement

| what | result |
|---|---|
| the twelve files | 2 500 / 2 500 state **and** 2 500 exact-clock each (unchanged) |
| whole MAME corpus | 317 500 / 317 500 state, 317 500 exact-clock, 127 files |
| `comment-states.py --check` | 0 findings on the ten `Cpu/*.cs` |
| `--complete` | 0 at `7000`, `4840`, `48c0`, `4e50`, `4e57`, `4e60`, `4e68`, `4e72`, `4e73`, `4e75`, `4e76`, `4e77`; **1 finding at `51c8`** (the order class above) |
| inventory (`comments-inventory.py --jobs 10`) | **36 red of 1 331 — none with states missing**, from 47 with 12 missing. The 36 are `DIVU`/`DIVS`/`MULS` 11 each, `DBcc` 1, the two `ILLEGAL_LINE` entries: all order-test |
| folds | **moved**: `d8fd571c…` / `3dbfa0ed…`, desktop executed 602, `_frclock_at_desktop` 596, 34 332.3 pops, 10 384 781 bus cycles, 4 151 993 instructions. The parent `9383989` reproduces the bar `9237fee6…` / `3b63f6b8…` with 10 385 890 bus cycles, 34 335.2 pops and the **same 4 151 993 instructions** in a detached worktree — the 1 109 cycles are the two effects net |
| gate | `scripts/cpu-shape-check.sh 9383989`: every row green except the folds, which is the pending blessing |

The pair has been measured **twice**, and only the second one is the pushable tree: the first reading
(`4ce3a66f…` / `3b91556c…`) was taken on `5265edc`, and a concurrent session then landed `#135`'s SCU
payload and re-blessed the bar (`a1bf6a9c…` → `9237fee6…`). A bless names a tree, never a patch, so
the branch was rebased onto that tip and re-run; the instruction counts are identical on both sides,
which says the two ports changed *when* the machine's cycles and bus reads fall, not *what* it runs.

One build read `RTR` 577 / 2 500 while `SR_SR` was written as the defined-SR mask: MAME's `SR_SR` is
`SR_I|SR_S|SR_T` (`0xA700`), so `RTR` keeps the old interrupt mask, supervisor and trace bits and takes
X/N/Z/V/C from the word it popped. `sr` was the only differing field on 1 923 records — the corpus's
column, not the comments, is what caught it.

## 3. What is left, in order

1. ~~The re-bless~~ — **done, on the owner's word**: `d8fd571c…` / `3dbfa0ed…` at desktop 602 is the
   bar (2026-12-01). The lesson it cost is worth keeping: the pair was first measured on `5265edc`
   (`4ce3a66f…` / `3b91556c…`), a concurrent session then landed `#135` and re-blessed underneath it,
   and the owner asked for the re-check rather than a quote — **a bless names a tree, so measure on the
   tree that pushes, after the rebase, every time.**
2. ~~The 36 order-test-only shapes~~ — **closed, 2026-12-01**, by the checker change this item named:
   `--complete` now takes its order from the listing's own `goto`s (plus the fall-through a state has
   when it ends on neither a `goto` nor a `return`) and asks one thing — **no state named before a
   state that must execute before it on every path** (its dominator). The printed text was never an
   order: a loop's layout interleaves its chains, an arm can be printed between another arm's states,
   and a structured loop with its last-bit exit inside the body is no rotation of that text. Inventory
   **36 → 0 red of 1 331**, with the two `ILLEGAL_LINE` entries reclassified as what they are — **not
   scripts** (no listing; `--complete` exits 2, the inventory counts them apart). The check still
   catches a misplacement: swapping `stop1`/`aaa01` in a copy reads one. `DBcc`'s `dbcc4`/`dbcc5` pair
   is a shared tail the new rule leaves unordered (the expired arm's name below the tail's text), which
   is honest and is said in the method's `ours:` paragraph. FINDINGS row 89, `design/cpu-scripts.md`
   and both skill copies carry the rule.
3. ~~`TRAPV`'s `trpv3` read~~ — **modelled, 2026-12-01.** The record's first transaction *is* a program
   read at `pc + 4` (my earlier reread of the JSON misread the harness's `PcShift`: the trace's `pc` is
   the record's `initial.pc − 4`). `EnterExceptionAsync` now takes `leadingReadAt`: its leading 4 is
   that read instead of an idle, issued **after** the status raise, which is `trpv3`'s own order and why
   the read is FC 6 even from user mode. `--trace 1` opens `r fc6 080988 a7f1` on both sides, 8 cycles
   each; the file stays 2 500 / 2 500 exact-clock, the corpus 317 500 on both columns, and the folds
   byte-identical. FINDINGS row 91; #138, the 24-bit address mask and the entry's trailing `n 2` are the
   three differences left on that record, and none is TRAPV's.
4. ~~#142~~ — **done, 2026-12-01.** The decode names the table's seven terms per family and answers
   `Family.Illegal` for the rest of the space (`LEA` 224 words, `PEA` 28; `LEA D0,A0`, `PEA (A0)+`, mode
   7's four data registers). The scripts still claim the whole space — the trap and its clocks are
   theirs. No corpus record can see it, so the table is the witness: `cpu-surface` 0 divergences,
   `--families` 303 606 / 303 606, corpus 317 500 both columns, folds byte-identical; FINDINGS row 90,
   the ticket's comment has the rest. #89's 65 536-opcode golden is the instrument that would grade the
   class by diff, and it does not exist yet.

## 4. Traps this session added to the method

1. **A green file is not a witness for a path its generator never drew.** `DBcc`'s expired arm had no
   record — the operands are random 16-bit registers and the smallest counter in 2 500 is 40 — so a
   wrong 12-clock charge sat in the handler behind a 2 500 / 2 500 file. Before writing a path off,
   ask what draws the operands, and check the second implementation in-tree (`Steem SSE`'s per-path cycle table carries the M68000UM's numbers *and* the bus-cycle count).
2. **`SR_SR` is `SR_I|SR_S|SR_T` (`0xA700`), not the defined-SR mask `0xA71F`.** `RTR` keeps those
   three bits of the old status and takes the condition codes from the popped word; `RTE` is the other
   mask. The comments pass cannot see a wrong mask — the charge and the name are all it checks — and
   the corpus's `sr` column is what does.
3. **An arm the ROM prints inside another arm's states is a finding, not a misplacement.** `DBcc`'s
   `dbcc6`/`bbci3` sit between `dbcc3` and `dbcc4`; name each block where it runs, say which
   positional fact forces the inversion in the `ours:` paragraph, and file it. Reordering the code to
   please `--complete` would be a lie about the execution.
4. **`--trace` counts non-`n` rows on both sides**, so a family whose whole change is one `n`-state is
   invisible to it — `STOP` now prints `n 4` against the reference's `n 4` with both counts reading 0,
   and the *evidence* is the read that is no longer in the list rather than a row that differs.
5. **A detail line that fits the column exactly glues its charge on.** The renderer's wrapped output is
   the safe paste; a hand-edited state line is how a 106-wide line and a missing charge arrive (both
   were findings here, and both were one paragraph's worth of hand editing).
6. **A printed listing is a layout, not an order — read the `goto`s.** The order test's finding set was
   the checker's, not the code's: six months of `ours:` paragraphs explained inversions the text test
   could not forgive, and the two divides could not have been laid out to satisfy it at all. Before
   filing an inversion again, ask what the listing's own edges say: alternative arms are unordered, a
   loop is a cycle, and only a state that must run first can be placed first.
