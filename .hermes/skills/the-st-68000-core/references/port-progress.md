# The port, batch by batch — where it stands

Living note; rewrite it in place as each batch lands (the full handoff for the current batch is under
`~/handoffs/`). Tickets **#80** (the campaign) and **#94** (the comments pass and its closure) are the
record.

**#94 closed the pass's own checks** (2026-12-09, landed as `7e31585`; campaign #82 closed with it): `scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs`
reads **0 findings in 13 files** (was 18), every member of `M68000.Scripts.cs` (93) and
`M68000.Instructions.cs` (29) opens with a quotation and its §, `M68000.Clock.cs` exists as the map's
`CLOCK GENERATORS` row (`Microcycle.PhaseAt`, no state, no duration), and `design/cpu-silicon.md` §5
carries the campaign's divergence list. The rule is **not** uniform in the other nine files (§3 of
`the-st-94-after-the-clocking.md`): do not read "122 of 122" as the whole core.

## 0. Where it stands

- The **corpus is closed**: MAME **317 500 / 317 500 state and exact-clock**, 127 files, and it has
  stayed closed through every port so far (a port moves placements, not totals — see
  `references/comments-pass.md` §6).
- The **comments pass has no script family left** — and, since the one-shape batch (§6), no handler
  family either: `scripts/comments-inventory.py --jobs 10` on the twelve-family tree reads
  **36 of 1 331 shapes red — none with states missing**, and every red one is an
  order-test finding of the loop/layout class (`DIVU`/`DIVS`/`MULS` 11 each, `DBcc` 1 and the two
  `ILLEGAL_LINE` entries), which is the owner's, not a work queue. The table is
  `/tmp/comments-inventory-88.txt`, not committed.
- Ported so far: `MOVE`/`MOVEA`, the ALU longs, the operand pair and the memory tail, the word/byte EA
  class, the immediates, the quicks, the single-operand five, `CMP`/`CMPM`, `MUL`/`DIV`, `JSR`/`JMP`,
  `CHK`, `ADDA.w`/`SUBA.w`, `ADDX`/`SUBX`, the status moves, the **bit operations** (69 shapes, five
  methods), the **shifts and rotates** (104 shapes, eight methods), **`MOVEM`** (28 shapes, five
  methods), **`Scc` + `TAS`** (16 shapes, two methods), the **packed-decimal group** (`NBCD` 8,
  `ABCD` 2, `SBCD` 2 — 12 shapes, three methods), **`LEA` + `PEA`** (7 + 7 shapes, two methods) and
  **`MOVEP` + `EXG` + `Bcc`** (4 + 3 + 2 shapes, three methods — §5) and the **twelve one-shape
  families** (`MOVEQ`, `SWAP`, `EXT.L`, `LINK`, the two USP moves, `STOP`, `RTS`, `RTE`/`RTR`,
  `TRAPV`, `DBcc` — §6). `IsScripted*` in `M68000.Scripts.cs` is the ledger — one predicate per
  family, and a family's row in `M68000.Timing.cs` goes when its script lands.
- **The BUS CONTROL unit is internal state, not a family** (#162, 2026-12-03): the manual's Figure 5-18(a)
  machine now lives in `M68000.Arbitration.cs` — seven states, seventeen transitions (ADR 0019 §4.1),
  `R`/`A` in and `G`/`T` out — with `check-arbitration` grading the table, the S0/S1 hold, the delayed
  grant, the two-stage synchroniser and the hook (an instruction with `BR` asserted ends its cycle with
  `BG`; the same instruction with none ends it with the unit still in `top`). It has **no `IsScripted`
  predicate, no timing row and no record**, and its inputs are #163's wires, so a corpus run and the boot
  pair are untouched by it: do not read `check-arbitration`'s rows as a port's work queue, and do not
  give the unit a per-cycle clock charge when wiring it — the corpus is exact-clock and the four
  acquire/release latencies are intervals, never suspensions (ADR 0019 §7).

- **The exception logic landed** (`#93`, seven code slices on `f185c43`, merged as `fb9c032`, record on
  `main` `19f255f`; corpus 317 500 both columns, `cpu-surface` PASS; main's folds — colour
  `5d3389ce…` / `05ff0dc3…` (786), mono `e0b21e33…` / `dc2c47a1…` (776) — and the 800-frame boot
  `ab733cbd…` / `4b87d979…`; G8 +0.21 ms median over five quiet-host pairs): `EnterExceptionAsync` has **two** call
  sites (the boundary's `A0` via `TakePendingExceptionAsync`, and `A0S`'s `TakeFaultAsync`), the entry is
  five named states (`EntryState`) that `Instruments.EntryStep` reads, `SSW` is the `Ssw` type, and
  `SampleIpl` is `INL`'s one writer. **The IPL hold is load-bearing**: sampled at the boundary with the
  level held four CPU clocks, `run.stream` is the parent's byte for byte; sampled without the hold it
  moves (280 115 426 → 280 047 052 bytes), and sampling a clock earlier moves it again. So the old
  "window on the log" was the part's input filter, and the ticket's one behaviour change is level 7's
  edge — which no wire on this board drives. The `--trace` command now collects `ClockObserver`'s rows
  and prints the entry's step per row; before it, every `n` row printed against a cycle row.

- **`LEA`/`PEA` landed** (the `script(#94)`, `docs(#94)` and `gate(#94)` commits of 2026-11-30, on top of
  `ada767d`; the bar is `063181c8…` / `29f97fa5…`, desktop executed 602, 34 335.2 pops): both files were exact-clock
  before and after, and the *boot* moved anyway — `.digest`/`.stream` both new — because the port moves
  bus instants inside the instruction, and the machine notices phase only where a device is sampled
  (interrupt acceptance; the FDC status poll, first real path change at frame 302). **The desktop figure
  was the bar's own sampling artefact** and is gone: `frames_to_desktop` is now the frame the guest first
  *executes* the desktop text, read from the instruction observer (`desktop_frames_sampled` keeps the old
  number as a diagnostic), and the run ends 150 frames after it — so two trees of one machine run the
  same number of frames and G8's `frame_n` comparison means something (#141).
- **G8 is a measurement of one thing at a time.** A Release build or a boot running elsewhere on the host
  while the row measures moves the figure by ~1.5 ms a frame — above the 10 ms budget with the tree
  innocent (parent 10.38 against child 10.37, deltas −0.01). Start the gate, then touch nothing until it
  prints its table.
- **The fold bar is the parent's, and it is not always `main`'s.** The `MOVEM` pair
  (`b78fe7c2…` / `4378575c…`, desktop 602) was `main`'s until `#125` put the drive in the machine:
  its drive detection moves the boot to `01dd3918…` / `f4b8d6ff…`, desktop 603, 34 316.9 pops a frame,
  and the owner blessed that pair on 2026-11-30 (`#125`'s handoff had already flagged it as his). **A
  folds row that is red before you touched anything is read against the parent's own boot, never
  against the constant** — that is what separates a pending re-bless from a port's bug.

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
  the `MUL`/`DIV` inversion does not appear. `nbcr3` is shared with `NBCD` — `--complete --op 4800` read
  red on `nbcr1`/`nbcr2` until that port, so naming the shifts' exit does not half-close it.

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
empty). Four listings, nine new states — `sccr1`/`sccr2`, `sccb1`/`sccb3`/`sccb2`, `tasr1`/`tasr2`, `tasm1`/`tasm2`
— and seven that were already named where their statement runs: `adrw1`/`adrw2` (the byte EA block,
`ReadSmallEaAsync`), `roaw2`/`nbcr3`/`morw2` (the word ALU tails) and the closing pair `b`/`mmrw3`.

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

## 4. The packed-decimal group — the sixth port, three methods, and the read before the store

`NBCD` 8 shapes, `ABCD` 2, `SBCD` 2, over two state sets and one ALU (the BCD ALU is `ControlStores.Bcd`,
the nano store's — it was `BcdCore`/`SetBcdFlags` in `M68000.Instructions.cs` before the port moved it): `NegateBcdAsync` (`nbcr1`/`nbcr2`/`nbcr3` in a register, `nbcm1`/`asbb6`/
`morw2` in memory after the byte EA block), `AddBcdAsync` and `SubtractBcdAsync` (`rbrb1`–`rbrb3` in a
register, `asbb1`–`asbb6` + `morw2` in memory). Two methods for the arithmetic pair because the ROM
keeps the same state names and changes only the ALU's text (`alu_abcd8`/`alu_sbcd8`), and a state may be
named once in a method — `bcsr2`'s ruling in the bit operations, one family over.

- **the instruction's read lands before the store.** `asbb6` is `m_au = m_at; read at m_aob` and `morw2`
  writes after it — the state `Scc`'s and `TAS`'s memory forms end on one script over. The handler wrote
  first and let the closing fetch follow: exact on the clock column, wrong on the bus (`--trace 16` on
  `NBCD (A0)` was operand → write → program word, and is now operand → program word → write).
- **`asbb1`'s 2 clocks lead.** The memory form's *first* state is the source's decrement, where
  `InstructionOwnClocks` charged `_own` at the close — after the store. `asbb2` (the commit) and
  `asbb5` (the ALU) charge nothing of their own.
- **the memory forms take their address through `ReadSmallEaAsync`**, so a predecrement's or an indexed
  EA's 2 is spent with no read (`--trace 2` on `NBCD -(A1)` had a program read before the operand —
  `TAS`'s finding, one family over).
- **the register forms do not move**: `ClocksAsync(_own, prefetch: true)` issued the read before its
  charge, and a register write is no bus cycle, so only the two memory forms were visible at all.
- **`NBCD`'s illegal encodings grew the trap**: `4808`–`480f` (an address register) and `483a`–`483f`
  (PC-relative, immediate, the invalid mode-7 registers) have no script in the ROM and no record in
  either corpus, and the handler ran them against address 0. `TAS`'s mode 1 fix covered **one** encoding;
  this one is fourteen — which is why the sweep has to be the whole opcode block and not "the classes
  MAME lacks". `--complete` on them exits "no states in the listing", the documented skip.
- **the folds did not move**: the Debug `boot --frames 800` is byte-identical to the parent `66d2dfb`'s
  (`01dd3918…` / `f4b8d6ff…`, desktop 603, 34 316.9 pops). That pair is `#125`'s drive detection, and
  the owner blessed it on 2026-11-30 — the bar had been stale on `main` before this port started.

## 5. `MOVEP`, `EXG` and `Bcc` — three name-only ports, and a listing that was the tool's

Nine shapes, three methods, **and nothing moved**: all three files were 2 500 / 2 500 state and 2 500
exact-clock before and after, the corpus stayed 317 500 on both columns, and the boot's pair is the
parent's byte for byte (`063181c8…` / `29f97fa5…`, desktop 602, 34 335.2 pops) — no re-bless asked for.
Each of the three was already the listing's order, and the port's content is the names:

- **`MOVEP`** — four listings over two shared tails: `mpiw3`/`mpiw4` close the word load *and* the long
  one (`mpil4` is the third byte, `mpiw3` the fourth), and `mpow2`/`mpow3` are both stores' last two
  bytes. "0 idle states" in the listing's footer, no residue in the table, all 5 000 records exact
  before the port. The one behaviour the handler lacked is `mpil4`'s `set_16h`: the long load commits
  its high word **before** the last two byte reads, so a fault on either leaves the register
  half-written.
- **`EXG`** — `exge1` (both register reads, 0 clocks), `exge2` (both writes and the instruction's one
  read, 4), `rcal3` (the queue copy and the form's 2 clocks **after** the read). The handler's row
  charged that same 2 through `CloseInstructionAsync`'s `prefetch: true`, which issues its read before
  its charge — so the two instants were already the listing's and the port could not move them. The
  three forms differ only in which file each opcode field names, read off bits 7-3.
- **`Bcc`** — **two** listings, not one: the byte form's displacement is the opcode's own low byte
  (`m_ftu`) and the word form's is the queue's word (`m_dbin`), so the byte form has its own
  `bbci1`/`bbci2` against the word's `bbcw1`/`bbcw3`/`malw3`. Taken, both are `bbci1`/`bbcw1` (2) →
  `bbci3` (4, the target's read) → `b`/`mmrw3` (4) = 10 clocks and two reads; falling through, the byte
  form is `bbci2` (2) → `b`/`mmrw3` (4) = **8 clocks and one read**, and the word form adds `malw3`'s
  read (12 and two). The corpus's clock column is what says so on every record.

**The finding is the instrument.** `microcode-walk.py` had been printing the *word* listing for every
byte-form branch opcode, so `--complete` never asked for `bbci1`/`bbci2` — and that same bug hid
`BSR.b`'s `bsri1`–`bsri3`, which the already-landed `BSR` port had therefore never named. The cause is
one line in the vendored generator's `i` entry point: it passes the instruction's **operand list**
where the mask belongs, so `# Avoid the rel16 case when looking for rel8` (`irmask == 0xff00`) never
fires. `scripts/microcode-walk.py` patches it the way it already patches the `s` mode's
one-argument call (the vendored tree stays byte-identical to its SHA256SUMS), and the four names are
named where they belong now. **A listing can be the tool's** — and the clock column is the column the
tool cannot fake: 8 against 12, one read against two, on every record of both shapes.

## 6. The twelve one-shape families — the last batch, and two behaviour changes

Twelve scripts and ten predicates, one commit's worth each of names — `MoveQuickAsync`, `SwapAsync`,
`ExtendLongAsync`, `LinkAsync`, `MoveToUserStackAsync`, `MoveFromUserStackAsync`, `StopAsync`,
`ReturnFromSubroutineAsync`, `ReturnFromInterruptAsync` (one method for `RTE` **and** `RTR`, whose
`rte_df`/`rtr_df` are the same four states), `TrapOnOverflowAsync` and `DecrementAndBranchAsync`. Every
file was 2 500 / 2 500 **and** exact-clock before the port, and every one still is — so the batch looks
like §5's name-only work, and it is not, in two places:

- **`STOP`'s status word is a queue word.** `stop1` + `aaa01` are 2 + 2 clocks and **no bus cycle**: the
  record is `[n 4]`. The handler's `FetchAsync` refilled the slot behind the head, so 1 230 of the file's
  records had one bus cycle more than the reference — the clock column agreed (4 either way) and the
  `--trace` never showed it while the instruction ended there.
- **`DBcc`'s counter-expired path is 14 clocks with a wasted read.** `dbcc3` reads the target *before*
  it tests the decremented counter, so the expired path is that read, `dbcc5`'s useless read of the
  displacement word, and `dbcc4`/`roaw2`'s read at the target's second word. **No corpus record can
  see it** — the file's 2 500 counters start at 40 — and `Steem SSE`'s table (the T2 referee) reads
  `counter exp 14(3/0)` with the comment "fetch useless operand", the M68000UM's number. The boot's
  `dbra` exits are this path: it moves the folds.

Both divergences this batch recorded are **closed**. `TRAPV`'s `trpv3` read was not issued
(`EnterExceptionAsync` charged the entry's `n 4` instead — 4 clocks either way, and the file was exact on
both columns); `EnterExceptionAsync` now takes a `leadingReadAt` address and `TRAPV` passes `_au + 2`, so
the entry's leading 4 is that program read, raised-after-SR as `trpv3` has it (FINDINGS row 91).
`DBcc`'s order-test finding — the ROM prints `dbcc6`/`bbci3` between `dbcc3` and `dbcc4` — closed with
the checker change below (`#94`: the execution order leaves alternative arms unordered).

Two traps the batch paid for, beyond §5's three: (4) **the corpus cannot sample a boundary its generator
never drew** — a path the listing has and no record reaches is graded by the folds and by a second
implementation (`Steem SSE` in-tree, `LENGTH.md`'s census), never by "the file is green"; (5) **`SR_SR`
is `SR_I|SR_S|SR_T`, not the defined-SR mask `0xA71F`** — `RTR` keeps only those three bits and takes
X/N/Z/V/C from the word it popped, and reading `SR_SR` as `0xA71F` left the old condition codes in
place (577/2 500 for one build, `sr` the only differing field).

## 7. The work order left, by measured shape

| family | shapes |
|---|---|
| none on the script side | 0 |

**Nothing.** The inventory read 36 red of 1 331 after this batch — `DIVU`/`DIVS`/`MULS` (11 each, the
loop-listing question), `DBcc` (the arm interleaved) and the two `ILLEGAL_LINE` entries, every one an
order-test finding with no state missing — and 0 after the checker change of 2026-12-01: `--complete`
now takes its order from the listing's own `goto`s and asks only that no state be named before a state
that must execute before it on every path (its dominator). The printed text was never an order: a loop's
layout interleaves its chains and prints an arm between another arm's states, and a structured loop with
its last-bit exit inside the body is no rotation of it. The check still catches a block pasted one state
too high (a swap of `stop1`/`aaa01` in a copy reads a finding), which is what the text test was for.
`#142` (the illegal `LEA`/`PEA` encodings still named in `M68000.Decode.cs`) stays a ticket, not a
port's business: no corpus record can see it, because the surface grades records.

**Three instrument traps from this batch.** (1) **A listing can be the tool's** — §5, and the fix is
in `microcode-walk.py`, never in the vendored generator. (2) **A trailing comment is a code line to the
comments-only guard**: editing `await IdleAsync();  // bsrw1 — …` to name a second state makes the
guard non-empty, which is what it is for — the state line goes *above* the statement, and the trailing
text stays byte for byte. (3) `--complete`'s order test reads **one method at a time**, so a family
whose two listings share their taken arm (`Bcc`'s `bbci3`) is satisfied by naming a shared tail where
the helper expands it.

## 7. Verification, unchanged

`--failures` before and after (the failure **set** *and* the first differing field); `--corpus mame`
whole (317 500 both columns); `comment-states --check` on the ten `Cpu/*.cs`; `--complete` at **every**
legal opcode of the family (the sweep is cheap: `xargs -P 10`); the folds' own command from the repo root
— `scripts/cpu-shape-check.sh`'s `FOLD_FRAMES`, **1 400** today, and a pair taken at 800 frames has
different shas and is not comparable with the blessed one — and `validation-harness diff` + `--trace
<record>` + `--reads` when they move; `G8` three
interleaved Release pairs on a quiet host (`ps -eo pid,pcpu,args | grep validation-harness`, load < 1).
Environment in the same command:
`export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.

**Writing a new bench rather than a port?** `references/checks-and-falsifiers.md` — the rows from the
design, the mutation run that proves they can fail (and the `touch` that keeps `dotnet build` from
reusing a mutated binary), the `InternalsVisibleTo` seam for state the freeze keeps off the surface, and
why a mutation that stays green is a finding about the check.
