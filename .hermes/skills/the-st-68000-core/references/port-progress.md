# The port, batch by batch — where it stands

Living note; rewrite it in place as each batch lands (the full handoff for the current batch is under
`~/handoffs/`). Tickets **#80** (the campaign) and **#94** (the comments pass and its closure) are the
record.

## 0. Where it stands

- The **corpus is closed**: MAME **317 500 / 317 500 state and exact-clock**, 127 files, and it has
  stayed closed through every port so far (a port moves placements, not totals — see
  `references/comments-pass.md` §6).
- The **comments pass has no script family left**: every red shape is a handler, so it waits on its
  port. `scripts/comments-inventory.py --jobs 10` on the `Scc`/`TAS` tree reads **82 of 1 331 shapes
  red — 47 with states missing, 35 order-test only**.
- Ported so far: `MOVE`/`MOVEA`, the ALU longs, the operand pair and the memory tail, the word/byte EA
  class, the immediates, the quicks, the single-operand five, `CMP`/`CMPM`, `MUL`/`DIV`, `JSR`/`JMP`,
  `CHK`, `ADDA.w`/`SUBA.w`, `ADDX`/`SUBX`, the status moves, the **bit operations** (69 shapes, five
  methods), the **shifts and rotates** (104 shapes, eight methods), **`MOVEM`** (28 shapes, five
  methods) and **`Scc` + `TAS`** (16 shapes, two methods). `IsScripted*` in `M68000.Scripts.cs` is the
  ledger — one predicate per family, and a family's row in `M68000.Timing.cs` goes when its script lands.
- **The MOVEM port landed and its pair is `main`'s**: `a3f8161` (script) + `6bcdf96` (skills) + `0c26c32`
  (bless) on `3de087c`, and `scripts/cpu-shape-check.sh 3de087c` reads **all four rows PASS**
  (`runs/20261129T213236Z`): corpus 317 500 both columns, folds `b78fe7c2…` / `4378575c…` at desktop
  602, G8 median **+0.07 ms** at n 751, interface frozen. The four documents that state the pair
  (`cpu-shape-check.sh`, `design/cpu-silicon.md` §6/§7, ADR 0015, `FINDINGS.md` row 85) moved with it.

## 1. The shifts and rotates — the second port, and the pair moved again

`ASR`/`ASL`/`LSR`/`LSL`/`ROXR`/`ROXL`/`ROR`/`ROL` are **eight** methods plus a `LineEAsync` dispatcher
and `ShiftKind`. Eight, for the bit operations' reason one alphabet over: the ROM reuses the whole state
set (`srrw1`/`sriw1`, `srrw2`, `srrw3`, `nbcr3` for byte and word; `srrl1`…`srrl5` for long; `sftm1`,
`stmw2`, `morw2` for the memory form) and changes **only the ALU's text** under it. The eight bodies
differ in the `ShiftKind` and the direction they hand `Shift` — and in nothing else.

- **the run's clocks are states**: `srrw3`/`srrl3` is **one state per turn** (the handler had
  `2 + 2 × count` as the table's `_own`), so the family's data-dependent clock is nameable and gradable.
- **the register form's bus order did not move** — `ClocksAsync(_own, prefetch: true)` issues the read
  before its charge, and `--reads` over the 2 500 records of `ASR.w` is identical on both trees.
- **the memory form's read order did**: `stmw2` (the closing read) before `morw2` (the write), where the
  handler read, wrote and fetched last. That is `bcsm1`/`bcsm2` one family over, and it is what moved
  the pair — to `7f146ce6…` / `71ea4c13…`, desktop 602, 34 122.2 pops, the third re-bless of the
  campaign (`2aab2fd`, the owner's).
- **`--complete` reads 0 at all 432 legal opcodes** of the family: the loop is one state repeated, so
  the `MUL`/`DIV` inversion does not appear. `nbcr3` is shared with `NBCD` — `--complete --op 4800`
  still reads red on `nbcr1`/`nbcr2`, so `NBCD` is not half-closed by it.

## 2. `MOVEM` — the fourth port, and the closing read moves after the walk

Four scripts over one mnemonic, and five methods in `M68000.Scripts.cs`: `MovemStoreAsync` (the
accumulating classes, `stmr*`/`stmd*`/`stmx*`/`smaw*`/`smal*`), `MovemPredecrementAsync` +
`MovemPredecrementLongAsync` (`push*`, two methods because the ROM keeps two copies of `push5`),
`MovemLoadAsync` (`ldmr*`/`ldmd*`/`ldmx*`/`lmaw*`/`lmal*`) with `MovemLoadWalkAsync`, and
`MovemPostIncrementAsync` (`popm*`). The walk is `PREN` — the list is the loop's state, `LoadPren` /
`StepPren` / `StepPrenReversed` (M68000.ControlStores.cs), and `PrenEmpty` *is* the exit test.

- **the mask costs no bus cycle**: it is the word the decoder prefetched (`m_movemr = m_dbin`), and
  `FetchAsync` is its pop; a class's first read (a displacement, an index word, an absolute address)
  is that same pop's own refill, so one call expands two states.
- **the closing read moved after the walk**, which is the whole of the port: the handler issued the
  transfer's own `PrefetchAsync` before it, so `MOVEM.l #,(A0)` read both words up front (and the
  closing word was never read again); the listing puts it in `mmrw2`/`mmaw2`+`mmrw3`, after the last
  transfer. `--trace` on either direction shows the reference's order now.
- **the long `-(An)` store writes the low word first**, at the higher address (`push4`), the high one
  below it (`push5`) — the handler wrote high-then-low. It also deletes the odd-base special case.
- **a faulting transfer owes its state's 4** (`ChargeAbortedReadAsync`): `Cycle` charges the abandoned
  cycle and the script the state, which is why the faulting records read 4 short until every walk site
  called it. Measured: 2 694 records across the two files.
- **`--complete` reads 0 at all 140 legal opcodes** (34 store + 36 load per size); the illegal forms
  (`0x48D8`/`0x48F8` storing to `(An)+`) still trap with no extension word read, and `--complete` on
  them exits "no states in the listing", the documented skip.
- **the fold pair moved** to `b78fe7c2…` / `4378575c…` (desktop 602 and 34 122.2 pops unmoved, first
  differing batch 10 354 of 15 209 572, same instant window). The parent `9242b73` reproduces
  `7f146ce6…` / `71ea4c13…` exactly in a detached worktree, so the pair is the parent's and the port
  moves it — **the owner blessed it on 2026-11-29, and `FINDINGS.md` row 85 is the record.**

## 3. `Scc` and `TAS` — the fifth port, nine states, and the prefetch that had to leave

Two methods: `SetConditionAsync` (line 5, `IsScriptedScc` = bits 7-6 set and mode ≠ 1, which is `DBcc`'s)
and `TestAndSetAsync` (line 4, `IsScriptedTas` = `(op & 0xFFC0) == 0x4AC0`, the encoding `TST` leaves
empty). Four listings, nine new states — `sccr1`/`sccr2`/`roaw2`/`nbcr3`, `sccb1`/`sccb3`/`sccb2`/`morw2`,
`tasr1`/`tasr2`, `tasm1`/`tasm2` — and seven that were already named where their statement runs:
`adrw1`/`adrw2` (the byte EA block, `ReadSmallEaAsync`), `nbcr3`/`roaw2`/`morw2` (the word ALU tails) and
the closing pair `b`/`mmrw3`.

- **`Scc`'s memory form reads the byte it stores** (`adrw2` → `sccb2`/`sccb3` → `morw2`), and its
  register form is 6 clocks when the condition holds (`sccr2`'s read, then `nbcr3`'s 2) against 4 when it
  does not — `roaw2` is the store **and** the instruction's read in one state.
- **`sccb2` and `sccb3` are one branch's two states, and each is the same read.** They are named above
  the one `TrailingFetchAsync`, in the listing's own order (`sccb3` is the label the ROM emits first),
  with the `ours:` paragraph saying which arm `set` picks — the documented escape for a statement pair
  that is two states.
- **`TAS`'s memory form must not prefetch, and that is what the port moved.** The handler took its
  address through `EaAddressAsync`, which spends a predecrement's or an indexed EA's 2 with
  `prefetch: true`: `--trace 38` on `TAS -(A2)` read `r fc6, r fc5, w fc5` where the reference reads
  `n 2, r fc5, n 2, w fc5, r fc6`. `ReadSmallEaAsync` spends the same 2 with **no** read — `Scc -(A7)`'s
  order already — so both families share it now, and the clock column never noticed (2 500 exact-clock
  either side).
- **`TAS`'s mode 1 (`0x4AC8`) has no script in the ROM and no `.lst` entry**: it traps with vector 4
  now, where the handler read address 0 and stored to it.
- **The folds did not move, so no re-bless was asked for**: `b78fe7c2…` / `4378575c…`, desktop 602 (596),
  34 122.2 pops a frame — EmuTOS executes neither memory `TAS` nor `Scc` in the first 800 frames (row 81
  said the same of `TAS` alone).
- **`--complete` reads 0 at the 850 opcodes whose listing exists** (800 `Scc` + 50 `TAS`). The 102 it
  exits on are the ones MAME's table has no entry for: the PC-relative classes it does not carry and the
  modes `Scc`/`TAS` do not allow (`TAS`'s mode 1, `Scc`'s immediate and invalid mode-7 regs).

## 4. The work order left, by measured shape

| family | shapes | | family | shapes |
|---|---|---|---|---|
| `BCD` (`NBCD` 8, `ABCD` 2, `SBCD` 2) | 12 | | `LEA` / `PEA` | 7 / 7 |
| `EXG` | 3 | | `MOVEP` | 4 |
| one each: `DBcc`, `EXT`, `LINK`, `MOVEQ`, MOVE from/to USP, `RTE`, `RTR`, `RTS`, `STOP`, `SWAP`, `TRAPV` | 12 | | `Bcc` | 2 |

The 35 order-test-only shapes are `DIVU`/`DIVS`/`MULS` (11 each — the loop-listing question) and the two
`ILLEGAL_LINE` entries; they are the owner's, not a work queue.

## 5. Next: the BCD group (12)

`NBCD` 8, `ABCD` 2, `SBCD` 2. `nbcr3` already has eight homes in the shift methods, so `NBCD`'s register
listing has one state named and `nbcr1`/`nbcr2` are the port's own — check `--complete --op 4800` before
and after, because naming `nbcr3` in the shifts leaves `NBCD` counted while it excludes `nbcr3` from that
listing's order test. `ABCD`/`SBCD` are `asbb1`–`asbb6` (`rbrb1`–`rbrb3` is the register form, already
named once from `SBCD D3,D2`'s listing). Then `LEA`/`PEA` (`leax0`/`leax4`, `peax0`/`peax4` — the
`IndexedBlockIdleAsync` second charge is already in the handler), `MOVEP`, `EXG`, `Bcc` and the twelve
one-shape families.

## 6. Verification, unchanged

`--failures` before and after (the failure **set** *and* the first differing field); `--corpus mame`
whole (317 500 both columns); `comment-states --check` on the ten `Cpu/*.cs`; `--complete` at **every**
legal opcode of the family (the sweep is cheap: `xargs -P 10`); `boot --frames 800` from the repo root
for the folds, and `validation-harness diff` + `--trace <record>` + `--reads` when they move; `G8` three
interleaved Release pairs on a quiet host (`ps -eo pid,pcpu,args | grep validation-harness`, load < 1).
Environment in the same command:
`export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
