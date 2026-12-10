# `#201` — the instruction file is dissolved, and one conversion in it was not a move

**Branch `201-dissolve-the-instructions-file`, 14 commits off `510c47b`, merged with `main`'s
`8f0a36b`, gate run on the merge `c7df7f5` with a clean tree: PASS.** `src/TheST.Machine/Cpu/
M68000.Instructions.cs` — 1,682 lines, 38 members — is deleted. The entry and the dispatch are
`M68000.cs`'s over `Decode.EntryOf`; the nine per-line bodies, the line entries and the address
machine are `M68000.Scripts.cs`'s with their states. Everything the corpus can see is unmoved, the
boot pair is unmoved on both trees it was measured against, and the folds are `main`'s blessed
pairs (§5).

## 1. The commits, and the words each was allowed

| commit | what moved | the words |
|---|---|---|
| `ffe1537` | `Decode.Entry`/`EntryOf` (the `A0` test, the three word-form tests, the line switch) and `DispatchInstruction` as one switch over it; `NextByA1`/`NextByA0` deleted | slice 3.1. The `Claim` strings are kept byte for byte — the golden's handler column is the proof |
| `47c1d22` | `ExecuteAsync`/`DispatchInstruction` → `M68000.cs` beside `Run` | slice 3.2, a cut-paste |
| `3912f45` | six RMW sites and `ReadEaAsync`'s byte/word tail onto `ReadSmallEaAsync` | slice 3.3 — **reverted** in `233acc0`, see §3 |
| `9af7b3f` | `MoveByteAsync` (MOVE.B's live script), `MoveAsync` deleted; the dispatch's three MOVE arms name their callee | slice 3.4, family 1 |
| `bd6a40d` | `Line0Async`, `Line0ImmediateBodyAsync`, `ImmediateToCcrOrSrAsync`, `AddValue`, `SubtractValue` | family 2 |
| `f6b7f1b` | `Line4Async`, `Line4BodyAsync`, `MiscAsync`; four dead arms deleted | family 3 |
| `25128f6` | `Line5Async`, `Line5MemoryAsync` | family 4 |
| `505bdea` | `Line6Async` | family 5 |
| `d9a8bb6` | `Line8Async`, `Line9Async`, `ExchangeArithmeticAsync` | family 6 |
| `c111b70` | `LineBAsync`, `LineBBodyAsync`, `LineDAsync`, `LineDBodyAsync` | family 7 |
| `09d09cb` | `LineCAsync` | family 8 |
| `db04705` | the 13 address-machine members and `SizeBytes`; `BitLength` deleted (no caller in the tree) | family 9 |
| `8d48db6` | `git rm` the file; the map's row, §1's paragraph, `design/cpu-scripts.md`, `cpu-silicon-todo.md` row 12, two `the-st-68000-core` references, `gen.py`'s note, `Decode.cs`'s header | slice 3.5 |
| `233acc0` | slice 3.3's converted sites back to `EaAddressAsync` + `ReadAtAsync` | the correction is a bless, not a move (§3) |

`decode-golden` matched at every one of the fourteen, so the dispatch's answers never moved.

## 2. The witnesses, before and after

| witness | parent `510c47b` | this branch `233acc0` (`c7df7f5` after the merge) |
|---|---|---|
| `--corpus mame` | 317 500 / 317 500, exact-clock 317 500, T2 corrections 4 445 | **same** (`T2 frames` 1 785 after the merge, `main`'s own count) |
| `decode-golden` | 65 536 / 65 536 | **same**, handler column byte for byte |
| `--clocks` (13 columns, 317 500 records) | — | **0 differing rows** |
| `--reads` (127 files × 2 500 records) | — | **0 differing rows** |
| `--corpus clk --dir tests/680x0/full` | 863 265 / 1 000 060, exact-clock 819 372, 66 red files of 124 | **identical, record for record** |
| `boot --frames 1400` (colour) | `510c47b`: 5d3389ce… / 05ff0dc3…, 786, 37 650.5 · `8f0a36b`: **4c060260… / 59ceddae…, 786, 37 646.5** | **same as `510c47b` on the branch, same as `8f0a36b` on the merge** |
| `boot --frames 1400 --monitor mono` | `510c47b`: e0b21e33… / dc2c47a1…, 776, 40 302.8 · `8f0a36b`: **b60344df… / b475e68b…, 776, 40 301.3** | **same on both** |
| `boot --frames 800` | `510c47b`: ab733cbd… / 4b87d979…, 786, 38 071.4 · `8f0a36b`: **89804647… / 18dfb5fc…** | **same as `510c47b` on the branch; byte-identical to `8f0a36b` on the merge** |
| `cpu-surface` | 0 divergences | **0** |
| `comment-states --check` | 0 findings in **14** files | **0 in 13** |
| comments inventory | 0 red of 1 331 | **0 red** (`--jobs 4`) |
| `tools/cpu-dissection/gen.py` + variant builds | ok | **ok** |
| `scripts/validate.sh` | — | **all rows pass except G8's absolute** (§5) |

**The sharpest proof is the pair of diffs, not the totals**: `--clocks` and `--reads` compared
column by column against the parent's own dumps read **zero differing rows** over 317 500 and
317 500 records. A total can hide a swap; a row cannot. And the fold returning to `5d3389ce… /
05ff0dc3…` in `233acc0` after `3912f45` moved it is the second half of the same proof: the moves
change no bus statement anywhere, which is exactly what a verification of the *conversion* alone
would have missed.

## 3. The conversion that was not a move, and why it is filed rather than kept

Slice 3.3's brief asked for the bodies to take their operands through the scripts' block. It held
on every CPU witness — corpus, clocks, reads — and **moved the boot pair**:

| tree | `boot --frames 1400` colour | desktop | pops |
|---|---|---|---|
| `47c1d22` (3.2) | `5d3389ce… / 05ff0dc3…` | 786 | 37 650.5 |
| `3912f45` (3.3) | `cca3518a… / d5717c53…` | 786 | 37 650.5 |
| `233acc0` (this) | `5d3389ce… / 05ff0dc3…` | 786 | 37 650.5 |

Same state, same pops, same guest work — a different **order inside the instruction**.
`EaAddressAsync` spends the address machinery's 2 clocks with `prefetch: true` (the program fetch
before the operand's read); `ReadSmallEaAsync` spends `pdcw1`'s idle and takes the read, leaving the
fetch to the closing steps — which is what the die's `pdcw1`/`pdcw2` do, and what `--trace 0` on
`LEA (d8,A2,Xn)` showed against the old tree (`r, r` where the reference reads `n 2, r, n 2, r`,
which `M68000.Scripts.cs`'s LEA block says in full). So the conversion is a **correction of a bus
placement** and not a relocation: the state corpus cannot see it, the record stream can.

A correction is a decision and a bless, not a move — the ticket's own bar is "the boot pair and
both folds unmoved" — so it is reverted on this branch and **filed as its own ticket** with both
pairs, the trace evidence and the three commits. The next session applies it as one commit and
asks for the blessing, or leaves it.

## 4. What the tree said that the brief did not

1. **"The second EA machine has no caller after the bodies move" is false.** Measured before
   touching it: `M68000.Scripts.cs` calls `EaAddressAsync` at **17** sites (the eight shifts'
   memory forms, `Scc`, `CMPM`, the MOVE tails), `EaAddressAfterIdleAsync` 1, `ReadAtAsync` 2,
   `ExtensionDisplacement` 15, `IndexValue` 22. The thirteen members are the *scripts'* address
   machine as much as the handlers', so they move whole and the block stays the one rule for the
   classes it names — the second machine is closed in `ReadEaAsync`'s delegation decision, not by
   deletion, and `233acc0` says why on the code.
2. **`Line4BodyAsync` was mostly dead.** Four of its eight cases — NEGX, CLR, NEG, NOT — re-implemented
   families that `IsScriptedSingleOperand*` claims in `Line4Async` before the body is reached;
   ~86 lines net deleted. **`TAS`'s arm was live in the same switch** and deleting it cost
   2 500 records on the first build: the corpus caught it in one run. `TST`'s fall-through read in
   that arm stays as the arm's own dead end, named as such.
3. **`$A` and `$F` never reached the old switch's exception arms.** The decode answers `Illegal` for
   both, so `Ioc` had already taken those words to `trap:ioc`; the golden's handler column has no
   `line:a`/`line:f` row in 65 536. The arms went with the chain.
4. **`BitLength` had no caller** in the tree (the divides count their own loop's iterations) — it is
   deleted, not moved. `AddValue`/`SubtractValue` are **not** the ALU's: `AluAdd16`/`AluSub16` are the
   die's 16-bit adders with no size mask, so the masked pair sits with their caller — the ticket's
   "the datapath's ALU" is one layer lower than the code.
5. **MOVE.B is not the word MOVE script with a lane.** Routing line 1 into `MoveScriptAsync` (the
   obvious "one MOVE script" reading) fails **2 497 of 2 500** records on the `(An)+` destination's
   byte step: the byte form's rules are its own, which is why `MoveByteAsync` moves as a family and
   `--complete --op 1000` is its check (it reads 0).

## 5. The bar as it stands, and the three G8 series

**Gate `scripts/cpu-shape-check.sh 8f0a36b` on the merge `c7df7f5`, tree clean: PASS** — corpus
317 500 / 317 500 both columns; folds `4c060260…`/`59ceddae…` (786, 37 646.5); mono
`b60344df…`/`b475e68b…` (776, 40 301.3); G8 median **−0.10 ms** at 6.56 ms; interface PASS.

`--corpus mame` **317 500 / 317 500 state and exact-clock**, `T2 corrections 4 445`, `T2 frames`
**1 785** (the merge brings `#72`'s MOVEM slice) · CLK full on the merge **864 218 / 1 000 060**,
exact-clock 819 372, **identical to `8f0a36b` alone line for line, the same 66 red files**
(`863 265` was `510c47b`'s, before `#72`'s slice) · `decode-golden` **65 536 / 65 536** ·
`validate.sh` **PASS**, every row, its own G8 **6.40 ms of 20.03, 5.96 on the desktop**, budget 7.00 ·
`boot --frames 800`
`ab733cbd…`/`4b87d979…` on `510c47b` and `89804647…`/`18dfb5fc…` on `8f0a36b`, both trees
byte-identical to their own parent · folds as above, and unmoved on both parents · `--clocks`/`--reads`
**zero differing rows** · `cpu-surface` PASS · `comment-states --check` 0 in **13** files · the
inventory **0 red of 1 331** shapes · the dissection variants build · `validate.sh` (§5.1).

### 5.1 The G8 row, three series on one box

The first run reddened the absolute sub-row, and the box was the reason. It is kept here because
deleting it would leave the next session to rediscover that this host moves the number.

| run | tree | stamps | parent (ms) | child (ms) | deltas | median | desktop window (ms) | loadavg |
|---|---|---|---|---|---|---|---|---|
| `20261210T220800Z` | `233acc0` | clean | 7.01 / 7.29 / 7.10 | 7.28 / 7.75 / 7.29 | +0.19 / +0.30 / −0.07 | **+0.19** (PASS) | 6.40–6.70 vs 6.59–6.96 | 1.2–2.4, sibling harness on a core |
| `20261210T230613Z` | `9c00d66` | clean | 6.66 / 6.49 / 6.42 | 6.67 / 6.54 / 6.59 | +0.28 / −0.09 / +0.26 | **+0.26** (PASS) | 6.23 / 5.97 / 5.92 vs 6.51 / 5.88 / 6.18 | 0.14 |
| `c7df7f5` (merge) | `8f0a36b` as parent | clean | 6.78 / 6.59 / 6.80 | 6.62 / 6.56 / 6.53 | −0.10 / −0.05 / −0.12 | **−0.10** (PASS) | — (same window both sides) | 0.2 |

The red run's **absolute** sub-row was over the budget on *both* trees and its delta was inside
`parent + 0.3`; the sibling session's own harness was sampled holding a core
(`/opt/data/the-st-wt/95-double-strobe/tools/validation-harness … boot --frames 1400 … --inject`,
100 %). The two quiet runs are the verdict, and they are two trees and two parents, not one run
re-rolled: nothing was tuned between them. A fourth reading, `validate.sh`'s single Release boot on
the pre-merge tree, read 6.83 ms a frame of 20.03 (6.38 on the desktop, budget 6.68) — the same
direction as the quiet series on the desktop and over its own run-mean budget, which is the row
`validate.sh` grades.

## 6. Traps that were real

1. **The brief's trap 1** — `MOVE.B` is line 1 and `IsScriptedMove` is lines 2/3: the body is live
   (2 650 golden words claim `line:1`). Moving it as a script is not routing it to `MoveScriptAsync`
   (§4.5).
2. **The brief's trap 5 was real and the brief was wrong about the size of the move** — the fold
   moved on a conversion that no corpus row could see. Any future "make the bodies use the block"
   work is a placement change and needs a bless.
3. **The brief's trap 9** — the checker went 14 → 13 files, and `0 findings in 13` is the pass.
4. **The brief's trap 6** — `gen.py` links `Cpu/*.cs`; a file that vanishes takes its members with
   it, so the variants' build is a gate row and it passes.
5. **The arms in a switch are not all reachable** — four dead and one live in the same method
   (§4.2): read the golden's handler column before deleting an arm, never the arm's own shape.

## 7. After it

- **#191** (the reading on every member) is unblocked: its nine dispatch members now live in
  `M68000.cs`/`Decode.cs` and their quotations are written where they landed.
- **#88** (the pins and the bus) is the map's frontier, with a green bar.
- The **EA placement correction** is filed as its own ticket with §3's table; it is one commit and
  one question.
