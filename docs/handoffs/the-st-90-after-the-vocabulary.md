# `the-st` — `#90` after the vocabulary: the selector, the branch unit, and the two formats

**Repo**: branch `90-sequencer`, worktree `/opt/data/the-st-wt/90-sequencer`, off `main` = `f6fdef2` (the
`#172` merge; `main` itself has since read `429ce29`).
**Not merged**: the branch is PR **#179** (the timing half) and this session's commits are on top of it;
the ticket is now whole, and the merge is the owner's word.
**Tickets in this tree**: `#172` (the bench), `#81` (MOVEM), `#89` (the decode), `#176` (the G8 host).

**Next ticket**: `#91` (the datapath: transfers over three sections, the ALU's 15×5 matrix), or `#92`
(what counts: `AU`'s six low bits, `PREN`'s walk, `DCR`'s one-hot line) — `#92` is the smaller and it
owns the one condition this session could not construct (`d4`). `#93` (the exception logic) owns the
`A0S` continuations. The owner picks.

## 1. What landed, by slice

| commit | what moved | the words it was allowed |
|---|---|---|
| `8731059` | `M68000.Sequencer.cs`: `AddressSource` (NMA · A1 · A2 · A3 · A0 · A0S), `FormatI(Ty)`, `FormatII(Nmba, Cbc)` + `Target`, `BranchCondition` (19 of the die's 21 CBC codes over 14 variables), `BranchValue(C1, C0)`, `Branch(cbc)`/`Branch(word)`, `NextByA1`/`NextByA0`/`NextByCondition`, and `cc`'s fourteen conditions moved here from `M68000.cs` | the ticket's "the two word formats as named types, constructed by the code that chooses the transition"; "`Branch(Condition cbc)` returning `(c1, c0)`, each arm named after the condition" |
| `8731059` | the call sites: the dispatcher reads its source (`Decode.Ioc ? NextByA0() : NextByA1()`, then `entry.Ty`); `MUL`'s `ms0`/`m01` (its row is the four-way `Target`), `DIVU`/`DIVS`'s `auz`/`c`/`n`/`z`/`nz1`/`nz2`, `RESET`'s countdown, `MOVEM`'s `enl`, `CHK`'s `nv`, `TRAPV`'s `v`, `Bcc`/`Scc`/`DBcc`'s `cc`; `AuZeroOnSixBits` and `Condition(int)` are arms now, not properties | "every transition names its source and, where it branches, its condition" |
| `8731059` | the wait-state rule as `ClocksAsync`'s remarks: a microword is two clocks, a bus state four, and a wait stretches *that* wait rather than costing a counter (§6.1) | "the wait-state rule as a comment where the charge meets the bus answer" |

**Four of the ticket's names the tree does not construct, and each says so where a reader meets it.** The
address register is not here (the ROM's words *are* the code, §10), so `FormatI` carries the one field
this tree has — the source (`TY`) — and the header names where `FC`, `NMA` and `C/I` live instead
(`AccessClass`/`FunctionCode`, the next statement, the queue's shifts). `A0S` is a *when*, not a value:
its two sites (`ResetSequenceAsync`, `TakeFaultAsync`) differ in the continuation, which is `#93`'s
block. `A2`/`A3` are asked where their answers are consumed (`Decode.A2`/`Decode.A3`), so a second
constructor would be an alias (ADR 0015 §2). And `d4`/`d4'` has no latch to read — `DCR` is derived
(`Decoder4To16`) and the walk that writes it is `#92`'s.

## 2. Each witness, before and after

| witness | `f6fdef2`, same command | this branch |
|---|---|---|
| MAME corpus, state | 317 500 / 317 500 | **317 500 / 317 500** |
| MAME corpus, exact-clock | 317 500 | **317 500** (3 926 250 internal clocks, 1 389 374 bus cycles) |
| `decode-golden` | 65 536 / 65 536 | 65 536 / 65 536 |
| `decode-vectors` | 60 167 / 60 167 | 60 167 / 60 167 (5 369 runtime) |
| census (`decode-illegal-census.py`) | 0 / 0, empty queue | 0 / 0, empty queue |
| folds, a Debug `boot --frames 800` from the tree root | `92d362bc…` / `524c2002…`, desktop 787 | **byte-identical** — 5 219 426 instructions, 4 532 exceptions, 12 139 037 bus cycles, 38 001.1 pops a frame |
| folds, the gate's Debug `boot --frames 1400` (the blessed pair's command) | `abaa6970…` / `781ad6cc…` | **byte-identical** — 6 203 508 instructions, 6 799 exceptions, 14 730 751 bus cycles, 39 077.2 pops a frame, desktop 787 |
| CLK beside the gate, `--corpus clk --dir tests/680x0/full` | 863 265 / 1 000 060 | **863 265 / 1 000 060**, exact-clock 819 372 — unmoved |
| `cpu-dissection` `check`, `8a9c5b4`'s 120-frame capture | — (not run on the parent) | 2 064 384 cycles, 942 885 instructions, pc `e03c20`, sr `2300` in all four variants; `gen.py` + Release of both variants built 0/0 |
| `validate.sh` | — (not re-taken on the parent; its gate row is `f6fdef2`'s own, `runs/20261206T144745Z`) | **PASS** `runs/20261206T153143Z` — G8 **5.67** of 6.66 (5.95 on the desktop, n 936, 39 077.2 pops a frame, load 0.88) |
| `cpu-shape-check.sh f6fdef2` (child `ec0ee5b`; the tip `2c3a47b` is two doc lines later and no code) | the parent's three Release boots: desktop 6.90 / 6.17 / 5.87 ms | **PASS** `runs/20261206T154532Z`: corpus both columns, folds the blessed pair, G8 child 6.45 / 6.34 / 6.25 — deltas **−0.45 / +0.17 / +0.38**, median **+0.17 ms** against the `parent + 0.3` rule at the same n (149 frames a side, 39 077.2 pops both) — and the interface row (cpu-surface frozen, `gen.py` + both variants) green |

**The sharpest witness is the blessed pair reproduced with the command that made it, and unmoved.** The
gate's own Debug boot reads `abaa6970…` / `781ad6cc…` with 6 203 508 instructions and 39 077.2 pops a
frame — the numbers `f6fdef2`'s bar quotes — and the bench replays a capture taken on `8a9c5b4` to the
same end state. Three independent statements that no bus instant moved, which is this half's whole bar
(its witness is the *absence* of a behaviour change, not a new number).

**The pair is the 1 400-frame boot's, and `--frames 800` reads a different one.** Both trees, run at 800
frames, print `92d362bc…` / `524c2002…` with 5 219 426 instructions; the gate row (`--frames 1400`, the
settle cut at 150 frames past the desktop, `n 936`) is where the blessed pair and the 6 203 508 come
from. The brief's §3 quoted them beside "a Debug `boot --frames 800`" — corrected in place: a fold pair
is quoted with the command that produced it, and the shape check compares parent ↔ child at 800, where
the absolute is nobody's blessing.

## 3. What the session found beside the ticket

1. **The die's 21 CBC codes are 15 variables.** `m68000gen.py`'s `=t` text for an inverse code is its
   base's, so `auz'`/`c'`/`n'`/`cc'`/`enl'` compute the same level and differ only in which word of the
   row the arm lands in — the ROM's slot map, which the unrolled code expresses as the order of its
   `if`s. Extracting the ROM's branch fields (a 12-line script over `microcode_table`) gives the 21 codes
   and the states that ask each; `d4`/`d4'` is the pair this core has no latch for.
2. **`MULU`'s row has three arms, not four.** Its `cgoto` is slot0/slot1/slot3, so `m_t = 2` (unsigned)
   runs `mulm4` — the next rotate — where `MULS` runs `mulm5`. The four-way `Target` keeps MULS's
   `signed` guard on the subtract arm; the row's four addresses are `020`/`060`/`0a0`/`0e0` and its base
   is `0e0 & 33f = 020`.
3. **`m_irc` in MAME is this core's `_ir`, not `_irc`** — the queue's head, and the `i11` test is made
   *before* the word is consumed (`aixw1`), which is why the arm reads `_ir`. This core's indexed classes
   read the same bit off the word in hand (`IndexValue`): same value, same instant.
4. **G5/G6 are red on an 800-frame Debug boot and that is the command's shape, not a defect**: the rate
   window needs 150 frames past the desktop and an 800-frame run ends 13 past it (`reached the desktop at
   frame 787, but G5 is red, G6 is red`). The gate's boot row uses `--frames 1400` for exactly that reason
   (`n 936`). Nothing filed.
5. **`FunctionCode` was already a method** (`int FunctionCode(AccessClass)`, the pins' FC) and its five
   values would have been `AccessClass`'s mapping a second time — so the format keeps `TY` and the header
   says where FC lives. A name-level finding, and the reason `FormatI` is one field wide.

## 4. The traps that turned out to be real

1. **A condition test is not a rule until you can see which latch it reads.** `auz`, `enl`, `nv` and the
   divide's `c`/`n`/`z` are `ISR`; `cc` is `PSW`; `v` is `PSW` in this core and `ISR` in MAME's listing
   (`TrapOnOverflowAsync`'s note, kept). `m_isr` and `m_sr` differ after any register write that does not
   refresh the latch, so an arm transcribed off the wrong word is 2 500 records of a red file.
2. **The branch value is two bits, and the sense is the *slot*, not the level.** Writing `Branch(CcNot)`
   to mean "the condition is false" would invert a value that is not inverted: the ROM swaps the arms'
   words instead. Grouping the primed members onto their base's arm is the fix, and the caller's `if`
   order carries the inversion.
3. **`NMBA`'s bits 7:6 must be *cleared* before the branch's land.** The substitution is
   `(Nmba & 33f) | C1 << 7 | C0 << 6`, not a bitwise or: `mulm4`'s own address is `0e0`, so a row base
   or-ed with the branch bits answers `0e0` for every arm — three of MUL's four arms would run
   `mulm4` and the product would never finish. The mask is the die's (`nmadr & 0x33f` in the
   generator's own graph walk), which is where it was read from.

## 5. The bar as it now stands (branch `90-sequencer`)

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0/0 · MAME **317 500/317 500 state and
exact-clock**, 127 files · CLK 863 265 / 1 000 060 beside it · folds `abaa6970…` / `781ad6cc…` (the
blessed pair, at the gate's `--frames 1400`) and `92d362bc…` / `524c2002…` at 800 frames — both identical
to `f6fdef2`'s under the same command · `cpu-dissection`: `gen.py` + Release of both variants, and
`check` replays 2 064 384 cycles to the same end state in A/B/C/D · gate **PASS**
`runs/20261206T153143Z`, G8 **5.67** of 6.66 (5.95 desktop, n 936, load 0.88) · `cpu-shape-check.sh
f6fdef2` **PASS** `runs/20261206T154532Z`: four rows — corpus, the blessed folds, G8 median **+0.17 ms**
inside the parent's 0.3 ms slack at the same n, and the interface (cpu-surface frozen, both generated
variants built) — the host read quiet on both runs, so no `#176` caveat is owed.
