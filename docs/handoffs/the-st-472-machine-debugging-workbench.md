# #472 — the machine-behaviour debugging workbench: process, knowledge, tools, and the probe/compare extensions

> **Brief for a fresh session.** Written 2026-12-20 on `origin/main` **`5a2214a0`** (after #461; the
> sibling session's #467 branch is in flight and is **not** part of this ticket — merge it or rebase
> on it as the tree requires). Ticket **#472**; parent sitting **#412**; the braindamage chain is
> **#434 → #440 → #452 → #467**, and the process below is what those sessions did, written down so
> the next machine-behaviour bug starts from the repository instead of a scratch copy of `stprobe`.
> Evidence lives outside scratch at `/opt/data/cache/stuck2-440/`, `/opt/data/cache/stuck2-452/`,
> and in session scratch (`/opt/data/cache/scratch-452/`, `/opt/data/cache/scratch-467/`); the
> scratch copies may be pruned, so Slice A rescues the tools first.

## 0. Setup and the one rule

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-472; mkdir -p "$TMPDIR"
cd /opt/data/the-st && git fetch -q origin
git worktree add -b 472-machine-debugging-workbench /opt/data/the-st-wt/472-machine-debugging-workbench origin/main
cd /opt/data/the-st-wt/472-machine-debugging-workbench
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
```

**One rule: an instrument observes; it never moves the machine.** The probe's instruction observer
and (Debug-only) cycle observer read state between instructions; they add no record, no wire write,
no wake, no fold. The delivered probe must leave `boot`'s digest, the two tubes' folds, the two wake
chains and G8 exactly where they are (witnessed at the end).

This ticket is analysis/instrumentation only: **`src/TheST.Machine` stays untouched**
(`git diff --stat <base> HEAD -- src/TheST.Machine` empty). It must not land or re-litigate #467's
machine fix.

## 1. The process the sessions converged on

Each step exists because skipping it cost a session. The loop is the same for any
"the demo does something wrong" report, from the owner's sitting on the live host to a landed fix.

### 1.1 Freeze the live failure before restarting

The owner's report (`#412`, rounds 1–3) comes from the Release Host page. Take the `dotnet-dump`
**before** stopping or resetting the process; `dumpobj` reads the fields with values:

- `MachineHost`: `FramesRun`, `TicksRun`/`_deadline`, `LastFrameMs`, `instructionsAtTickStart`,
  `IsPaused`, snapshot existence — proves the host loop alive or stuck.
- `M68000`: `_halted`, `_stopped`, `_busFaulted`, `_resetPending`, `_exception`/`_acknowledge`,
  `_acknowledgeLevel`, `_faultAddress`, `_sr`, `_pc` (`_au`/`_at`), `_ird`/`_irc`, `_ssp`.
- `Engine`: `MachineTime`, `Pops`, `Paused`, `StaleWakes`; `SystemControlUnit`: `_mfpLevel`,
  `_resolvedLevel`, `_vbl`; `TimersAndEvents`: `_pending`, `_enabled`, `_masked`,
  `_inService`, `_irqAsserted`.
- The RAM at PC (`_au`) is often the fastest explanation: `braindamage`'s boot code lives at
  low-RAM `$300`, matched against `braindamage_a`'s boot track at disk offset `$200` — not ROM.

`dotnet-dump` is a tool installed at `/opt/data/cache/scratch/tools/dotnet-dump` (`collect -p <pid>
-o live.dmp --type Heap`, ~300–375 MB; `analyze live.dmp -c "dumpobj <addr>" -c exit`). Record the
table, then stop the server and keep the dump/excerpts outside scratch (`/opt/data/cache/stuck2-440/`).

### 1.2 Turn the report into a deterministic replay

A report is not a test until it boots reproducibly without the host UI:

- The braindamage disks are store entries `9079582d5988370c.msa` (A) and `e5afa1ae565c150c.msa`
  (B) under `/opt/data/the-st/store/`. **Boot the `.msa` directly or the double-sided `.st` decodes
  (`/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st`, 839 680 B).** The two `braindamage_*.st`
  files under `/opt/data/cache/stuck2-440/` are single-sided half-disks — never boot those.
- The demo needs the swap: boot A, insert B at frame **2300** (after A loads and before the
  loader's poll of `$F01FE == $C60A`; with A still in, it spins at `$07FD54` forever). The harness
  has this: `boot --floppy A --insert-at 2300:B --frames N --out DIR`; `--insert-at F` without a
  path remounts the boot disk late (the #290 re-insert path).
- A single disk that freezes on its own (`braindamage_a` alone did not reproduce #434) means the
  defect is a *state interaction*, not necessarily missing from the demo: write a tiny bench row
  that sets the state (see 1.6) rather than burning full replays.
- Record the target in **demo-relative terms** (frames after the swap, guest instructions, field
  number), not the owner's absolute frame/instruction count: his 24 660 frames / 161 108 754
  instructions was the same demo-relative field as the replay's 9 456, 7 156 fields after B went in.

### 1.3 Compare against the oracle at a natural guest anchor

Both emulators are deterministic. Do not compare screenshots at wall-clock times; compare **RAM
and instruction streams at the same guest instruction**, once per field.

- **Anchor**: the timer-B heavy-path entry `$21634` in the 3D part — one hit per field, naturally
  numbered. Hatari's hit 1 (armed before boot) and the probe's global hit 1 agree; RAM is identical
  at hit 1 apart from the STE DMA-sound state and stack top.
- **Hatari** (vendored 2.6.1-devel) is the oracle of record: `/opt/data/cache/hatari-build/src/hatari`,
  `LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib`, `SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy`,
  isolated `HOME`. Flags: `--machine ste --memsize 1 --cpuclock 8 --sound off --vsync off
  --statusbar off --confirm-quit off --tos roms/emutos-1.4/etos256uk.img --patch-tos off --disk-a A
  --control-socket <unix socket> --log-level info`. **Realtime only**: `--fast-forward on` loops
  the AMEN starfield and never reaches the demo. Swap the disk with
  `hatari-option --disk-a <B>` when guest `$F01FE` reads `$C60A` (poll through `hatari-debug m w
  0x000f01fe-0x000f0202`).
- **Hatari control protocol** (Hatari connects to a Unix socket the driver binds/listens on; every
  command needs the tool prefix: `hatari-debug …`, `hatari-option …`; hex needs `0x`/`$`, bare `b`
  is rejected; do not use `--cmd-fifo`): breakpoint ladder
  `hatari-debug b pc = $21634 :N :trace :once :file cmds.txt`. `:N` fires at hits N, 2N, …
  (`:1` is **invalid** — omit the number to hit the first match, and `:once` removes it after that
  hit). `:trace` prints instead of dropping to the debugger; `:file` runs debugger commands on
  each hit (`savebin /path/hatari-hN.bin $0 $100000`). Arm a ladder (`:3 :5 :9 :17 :33 :65`) in
  one run. For the PC stream, at hit 5 a breakpoint runs `trace cpu_disasm`; at hit 9 another runs
  `trace none` + `savebin`. The log's instruction lines match `^0*([0-9a-f]{6}) ([0-9a-f]{4})`
  (the ~1 070 symbol-loading lines must be filtered). Screenshots are `.bmp` only in this build
  (no libpng): `hatari-debug screenshot <path.bmp>`.
- **Probe side**: `stprobe` (now to be `analysis-cli probe`, Slice A) dumps the same 1 MiB at
  `--ram-hit 3,5,9,17,33,65` and traces frames `F0:F1` with `--trace`; hit numbering agrees with
  Hatari when `--call-from` is not used.

### 1.4 Bisect the first divergence in bytes, then in instructions

For each ladder hit, dump 1 MiB of RAM from both and diff by address class:

| class | address range |
|---|---|
| graphics / work buffers / screen | `$025000..$0AA000` (screen pages live near `$0FE000..$0FFFFF`) |
| STE DMA-sound player state | `$0C3000..$0C3100` and `$0E0000..$0E6000` |
| stack residue | `>=$0FF500` |
| other | everything else, listed separately |

Separate a pre-existing independent divergence (the DMA-sound player state differed from hit 1
before #452; it turned out to be a knock-on of the bus timing, not a separate bug) from the first
**symptom-class** divergence. The #452 ladder's first graphics difference was between hits 5 and 9:
52 bytes at hit 9 (Hatari drew a diagonal edge into work buffer `$33672`; the-st had zeros), 999
bytes at 17, 10 418 at 33, 53 952 at 65, 78 647 total by hit 80.

Then slice the instruction stream across the bracket (hit 5 → hit 9): the-st `trace.txt`
(`frame clock pc opcode`, clock in model ticks = 4 per CPU clock, stamped at instruction entry)
against Hatari's `cpu_disasm` lines. In the #452 bracket the PC sequences matched for **854
instructions**, then diverged at `$21722`: the-st took the VBL interrupt (`$0C3062`) where Hatari
continued the sprite loop. The divergence was *timing of an interrupt*, not code:

- compute per-field statistics from the trace: instructions VBL→VBL, `$21718` loop iterations,
  heavy job / DL / `jsr $22998` counts, idle-spin `$213D0` iterations, and the clocks spent in the
  heavy path `$21634`→`rte`; here the-st executed ~6 000 instructions/field (≈290 spins) against
  Hatari ~10 800 (≈4 600 spins), and the heavy path cost **140 252 clocks** of the 160 256-clock
  field against Hatari's ≈83 000 (sitting 2's ~114 000 inferred budget was corrected in sitting 2's
  landing).
- subtler: an "ordinary instruction gap" ~1.5–2× nominal in the trace is a machine-path signal,
  not a core bug. The single-step corpus is the control: `cpu-tests --corpus mame` was
  317 500 / 317 500, exact-clock 100 %, throughout. Cross-check one instruction's cost with
  `Debug` `ClockObserver` / a tiny `SingleStepBus` vs machine comparison before blaming the core.
- Use `validation-harness cpu-tests --corpus mame --clocks <file>` (a file path) for a specific
  opcode's bus/internal clocks (`vector == 0` for the clean length), not as an arbitrary-code
  timing model; `scripts/microcode-walk.py --op <hex>` walks MAME's microcode for one opcode.

### 1.5 Localize the mechanism in the machine, not the symptom

Read the design doc's own sentence, then the chip's await/subscription/record rules. The #452
session found `AckStrobe` answered assertions at phase 8 **and** added `SlotTicks` unconditionally,
so a phase-8 assertion took 32 ticks (8 clocks) instead of 16 (4); the rule is "the external-slot
instant at or after one full bus cycle past the assertion", with a phase-0 assertion waiting 6
clocks because a zero-wait answer would collide on the shared `MD` wire with the video's group
deliveries (`ValueAt(instant)` last-writer). That collision is #467's subject.

Patterns that recurred:

- **One teachable rule in the design is the fix**: #434's own `ArmBurst` doc comment said RDY/BG
  are registered only while a FIFO is published; the `SoundEnabled` await passed them anyway, so a
  stale `HasRecordAfter` cursor (which ignores `Instant`) made `IsCompleted` synchronously true and
  the SCU spun forever inside the coroutine while `Engine.MachineTime` froze. A hang is not a FAIL
  line: the witness needs a wall-clock timeout around a background `Task.Run`.
- **All readers of a shared wire must move together**: #467's `AckStrobe` formula touched
  `M68000.Bus.cs` and the harness's own `BusDriver.cs:184` read `MD` by instant; fixing the chip
  alone leaves benches blind or red. `check-io-widths` (`$FF9203: $00FF → $0000 after a store of
  $5A`) is the cheap tell for a collision; boot TOS panic (480 exceptions, 467 bus faults, 0
  interrupts) is the full one.
- **Reset and exception edges are part of the rule**: #440 had three linked faults — MFP `/RESET`
  left the SCU's `MFPINT` level at 6 because `ResetRegisters` cleared `_irqAsserted` before
  `UpdateIrq` could drive it; a faulted interrupt acknowledge turned into `Spurious` but
  `_busFaulted` stayed set so `EnterExceptionAsync` read a double fault and halted the CPU; and
  `M68000.Run()` returned on `_halted`, so `/RESET` could never revive a halted 68000. Check oracle
  sources (`Chips/mfp.c`, `newcpu.c`, Steem) for the contract.
- **A fix that changes guest speed moves calibrated fixtures, not laws**: EmuTOS's empty-drive
  probe waits out a 1.5 s or 3 s `_timeout_gpip` timeout chosen from `flopvbl`'s once-every-8-VBL
  `motor_on` latch; #452 moved the desktop frame 939→1124 colour and 929→894 mono and flipped one
  boot attempt. Re-measure `check-disk-mediach` (`DesktopFrame`), `check-palette` (`BusDelay`),
  `check-reset`, `check-timers-interrupts`, `check-assets`, `check-video-oracles`; do not patch
  numbers to match memory. `dbra` is 12 clocks (48 ticks) on the four-clock bus, not 16.

### 1.6 Prove the mechanism with a small bench before touching the demo

Once the mechanism is named, write a deterministic unit row first (red before the fix, green
after) — e.g. #434's `BlockChecks` bench (`Enable(at)` writes `SCNTL` bit 0, `Program`, `RunTo`),
#440's `TheResetAndTheLevel` / `TheSpuriousInterrupt` / `TheHaltedPart`, #452's `check-phases`
recalculation. A full 9 000–12 000-frame replay is the final witness, not the debugging loop.

### 1.7 Verify both sides, then bless and record

A machine fix has two kinds of witness:

- **unit/row witnesses** red→green in `validation-harness`;
- **replay witnesses** on the real demo: crash gone (`pc=$00031e` never reached; later parts
  visible), flicker gone (per-field digest CSV has no lag-4 repeat; pictures show fills where they
  did), and **RAM agreement with Hatari** at the ladder hits (post-#452: hits 1/5/9 differ by only
  8–15 bytes of stack residue; the sound state agreed again).

Then follow the landing rules: folds and both wake chains move or stay; if they move, quote both
trees and ask the owner's word in the same turn as the PR (`the-st-handoffs` skill,
`references/fold-blessing.md`); measure G8 on a quiet host (11.00 ms budget as of #452) and say
which series is quiet if a sibling is building; run `scripts/cpu-shape-check.sh <parent>` and
`scripts/validate.sh` on the clean committed tree; prune `runs/` digests before grading; write the
after-record, closing brief and any residue ticket (the #452→#467 pattern).

## 2. What the braindamage sessions know (the map)

### 2.1 The demo

- **Disks**: A `9079582d5988370c.msa`, B `e5afa1ae565c150c.msa`; double-sided `.st` decodes at
  `/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st` (839 680 B, 82 tracks × 2 sides × 10
  sectors). B is inserted at frame 2300; the loader polls `$F01FE == $C60A`; the demo's own boot
  code at low-RAM `$300` matches A's boot track at offset `$200`.
- **Post-#452 timeline**: 3D part starts around frame 7729 (was 9376 on the slow bus); the old
  crash happened at frame 9456 / 82 937 682 instructions (`pc=$00031e`); after the fix a 12 000-
  frame replay passes 159 313 097 instructions (`pc=$0ffc40`) and reaches "ORDER UTOPOS® NOW!"
  (frame 9808) and the fire fractal (frame 10557).
- **Frames**: 1 line = 512 CPU clocks = 2 048 ticks; 1 field = 313 lines = 641 024 ticks = 160 256
  clocks; 1 CPU clock = 4 ticks. Harness "frames" are tick slabs of 641 024 offset from the raster
  field; `stprobe` frame boundaries are not raster line 0. `LineGeometryAt` line numbers can
  disagree by ±4 between runs for the same clock.
- **Timer B**: MFP timer B is in **event-count mode on DE edges**: `TBCR` ($FFFA1B) = `$08` (event
  count on DE edges, AER bit 3 selects the edge); `TBDR` ($FFFA21) `$19` (25) armed by the VBL
  continuation `$215E2`, then `$02` by `$21606`. Per field: `DeRecords` +400 (200 lines × 2 edges),
  `Timers.DeCounts` +200, `Timers.TimerBExpiries` +75.
- **Interrupt vectors**: VBL = vector `$70` → `$0C3062` (STE DMA-sound player; tail-jumps via
  vector `$74` → `$215E2`, which sets `usp=$21760`, arms timer B and `rte`s). Timer B = vector
  `$120` → `$21606` then `$2161E` (light: writes 4 palette words from `(usp)` to `$FF8240/$FF8244`,
  advances `usp` 8; when the word at `(a0)` is negative → heavy path `$21634`). The heavy path
  sets `sr=#$2300` at `$21636`, so VBL and further timer-B light interrupts fire *inside* it.
- **Heavy path ("frame job")**: `$21634` → `$21684 bsr $22930` → `$21688 movem` → `rte`, entered
  at raster line ≈236–240, cycle ≈98–110. Post-#452: 83 276 clocks; loop iteration 568 clocks;
  VBL at +36 904 clocks and 1 181 instructions into it (Hatari 1 236). Job pieces: `$21650 movem`,
  `$216D6` blitter regs + `$21718` sprite-blit loop (75 iterations of `dbf d7,$21718`, two small
  HOG blits each, XCOUNT=10, YCOUNT=2, HOP=2, LOP=3), `$214D8`, `$220EA` (3D matrix/vertex
  arithmetic), `$216AC` (advances work-buffer pointer), `$21A1E`, `$22930`.
- **Display-list loop `$22930`**: HOG clear of 3 000 words at `$2168E` (`$8A32`, `$8A2E=2`,
  `$8A36=$0BB8`, `$8A38=1`, `$8A3B=0` LOP=0, `$8A3A=1` HOP=1, `$8A3C=$C0` BUSY+HOG; 48 080 ticks =
  12 020 clocks = 3 000 × 4); count word at `$2202E` (6) into low-RAM `$D0`; records of 5 words at
  `$22030` (4 vertex byte-indices + dispatch d4); `tst.w d4; bmi` skips culled faces (4 of 6 have
  d4=-1); `jsr $22998(pc,d4.w)` → `$229DC`/`$229EC` → rasterizer stub `$22A32`; vertex table
  `$2206C`, sine table `$24E56`; next-record pointer `$229A8`; loop uses globals (`$D0`, `$229A8`)
  and is not re-entrant; all `$22930` calls come from `$21684`.
- **Main thread**: bytecode program run by the shared interpreter (`$1Bxx`/`$25xx`/`$22Axx`/
  `$22CB6`/`$7FFE rts`); idle spin `$213D0 bra.s *`. The interpreter uses the CPU stack (16-bit
  data and 32-bit return addresses interleaved; stack area `$FEA00`–`$FFFxx`; the 68000 interrupt
  frame is 6 bytes so SP is 2-mod-4 during handlers). Main and the timer-B job share interpreter,
  stack and display-list globals — the demo's re-entrancy hazard.
- **Sitting-1 crash chain (now gone after #452)**: heavy path line ~236 of field 9455 → DL runs
  its 2 visible faces → `rte` at clock 6 060 922 456 (field 9456) → main resumes mid-VM at `$1bd8`
  → a `$7FFE rts` pops `$2299C` with `$D0=0`, `$229A8=$2206C` → `$229A0 subq` → `$FFFF` → loop
  re-enters at `$22962`, reads the vertex table as a 7th record → `$22970 move.l 0(a1,d0.w),d0`
  with `d0=$FFE1` → odd EA `$2204D` → address error (vector 3 = `$302` catch-all) → `STOP #$2300`
  → wake falls into `$306` (clears palette with entry 0, `sr=#$2700`, `BRA.S *` at `$31A`).
  `M68000.PC` reads `$00031E` in the parked `BRA.S *` at `$31A` (prefetch adder).
- **Flicker witness (sitting 1, now gone)**: per-field digest CSV over 8300..9310 showed 51 fields
  repeating the digest of the field 4 earlier (gaps mostly 9–12); pictures 8616 filled cube → 8618
  outlines only → 8620/8621 repeat 8616/8617 → 8622 resumes. Post-fix the sequence advances
  8615/16/17 → 8622/23/24 in six fields (new fields 7207–7212) and no lag-4 repeat remains.
- **Work-buffer ring**: table `$247AE` longs; `base = table[i]`, buffer = `base+12`, stride
  `$177C` (6 012 = 12-byte header + 6 000-byte buffer); `$21698` = current base, `$2168E` =
  current base+12 (blitter dest); `$21692` = 6×hit, `$21696` = 4×hit (word counters).
- **Sound DMA**: `$C30F0` current sound-DMA pointer, `$E097A` (the-st) / `$E0A74` (Hatari) tilted
  sample buffer; the state differed from hit 1 before #452 and agreed after the bus fix.

### 2.2 The machine laws this chain landed (and the traps beside them)

- **#434**: a wait must subscribe to RDY/BG only while a burst FIFO is published; `HasRecordAfter`
  ignores `Instant` and `IsCompleted` ORs all subscribed wires. A synchronous spin keeps
  `Engine.Run` inside `DrainInstant → Execute* → continuation.MoveNext()`; `MachineTime` freezes
  and the SCU's own `guard > 2000` only covers `while (due <= Clock)`, not the outer loop.
- **#440**: MFP `/RESET` must drop the SCU's MFP interrupt line (don't clear `_irqAsserted` ahead
  of `UpdateIrq`); a faulted interrupt acknowledge becomes vector 24 spurious without reading as a
  double fault; a halted 68000 must wait on `Wires.Reset` so `/RESET` can revive it.
- **#452**: `AckStrobe` answers on the CPU clock's 4-tick grid one full bus cycle (16 ticks =
  4 clocks) after the assertion; a phase-0 assertion costs 6 clocks because the shared `MD` wire
  collides with video group deliveries at phase 0 mod 16. The external-slot grid is load-bearing
  for that reason; the harness `BusDriver` reads `MD` by instant too. All three are documented in
  `design/system-control-unit.md` §3/§5, `design/cpu-core.md` §5, `design/timers-and-events.md` §5.
- **#467** (sibling, in flight): shared `MD` read by sequence, answer formula on the 4-tick grid;
  see `docs/handoffs/the-st-467-md-wire.md`.

## 3. The instruments today (rescue these — they are the deliverable's raw material)

All of these are **outside the tree**; scratch copies are not guaranteed to survive. `#452`'s copies
are kept at `/opt/data/cache/stuck2-452/probe/` (stable), #467's working copy at
`/opt/data/cache/scratch-467/probe/`.

| tool | where | what it does |
|---|---|---|
| `stprobe` (`Program.cs` + `stprobe.csproj`) | `/opt/data/cache/stuck2-452/probe/` and `/opt/data/cache/scratch-467/probe/` | deterministic replay: floppy/media swap, frames, digests, RAM dumps, peeks, call-range ring with chip timing, instruction trace, PPM pictures, FDC log, Debug-only cycle watchpoints |
| `lin` (`lin-Program.cs`) | `/opt/data/cache/stuck2-452/probe/` | one-file linear 68000 disassembler: `lin <ram.bin> 0 <startHex> <endHex>` (built against `src/TheST.Emulator/TheST.Emulator.csproj`, Debug) |
| `analyze.py` | `/opt/data/cache/scratch-467/analyze.py` | the #467 trace diff/census (st vs Hatari PC stream, per-field counts, RAM dump diff) |
| `hatari_oracle.py`, `orch5.py`–`orch10.py` | `/opt/data/cache/stuck2-452/probe/` | Hatari realtime oracle drivers: boot A, swap at `$F01FE == $C60A`, screenshots, breakpoint ladders, RAM dumps, trace window |
| `validation-harness boot` | tree | the production boot/long-trace runner: `--floppy`, `--insert-at F[:PATH]`, `--frames`, `--out`, `--keep-frames`, `--probe-every`, `--trace`, `--frame-out`, `--screen-out`, `--vdi-log`, `--peek`, `--monitor`; digest/fold/G8 authority |
| seam debugger | tree | `debug-state`, `debug-cpu`, `debug-mem`, `debug-disk`, `debug-input`, `debug-emutos` (read-only projections) + `MachineDebugger` views |

`stprobe`'s flags (the contract to keep in `analysis-cli probe`):

```
--rom PATH               TOS image (default roms/emutos-1.4/etos256uk.img)
--floppy PATH            mounted at power-on
--insert-at FRAME:PATH   swap/insert media on that frame boundary (no ':PATH' remounts --floppy)
--frames N
--out DIR / --dir DIR    output directory
--frames-csv             frames.csv: frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff
--ram-at F[,F...]        full 1 MiB RAM at frame boundaries -> ram-F.bin
--ram-hit H[,H...]       full 1 MiB RAM at call-ring hit numbers -> ram-hit-H.bin
--peek F:ADDR:LEN        print hex at a frame boundary (repeatable)
--call-lo HEX --call-hi HEX --call-max N --call-from F --ring N
                         call-ring log calls.txt; header has clock/op/ring/line/cyc/lineTicks/tbe/
                         dec/der; --call-from lazily installs observers and renumbers hits from 0
--trace F0:F1            trace.txt: frame clock pc opcode (entry stamp; ticks, 4 per clock)
--no-digest              skip per-frame picture SHA (faster)
--picture-at F[,F...]    picture-F.ppm (P6, committed tube pixels; probe takes its own snapshot)
--fdc-log                dump FloppyCommand log at end
--read-watch LO:HI --write-watch LO:HI --watch-from F --watch-to F
                         cycles.txt (Debug build only; Release named refusal)
```

Known pitfalls to preserve in the new code: `--call-from` renumbers hits (compare dumps only from
the same `--call-from`); a Debug probe is ~6× slower (release ∥ ~95 s to frame 9 400, Debug ~9.5 min
— never use Debug for full replays); `--picture-at` needs a snapshot; line geometry ±4; the
borrowed probe's `stprobe.csproj` points at an absolute worktree path (make it relative to the
repo when promoted); the harness `boot` has `--insert-at` already, but not instruction traces,
call rings, RAM-at-hit, frames CSV, pictures, watchpoints.

Hatari recipes and traps are in §1.3 and §5; the #452 brief's §5 (`docs/handoffs/the-st-452-3d-
flicker.md` at commit `01f457ac`) has the full command detail if anything above is ambiguous.

## 4. What this ticket builds (exact extension shape)

### Slice A — the replay probe in the tree

1. **`TheST.Emulator.Debugger.ReplayProbe`** (public, reusable; it may sit beside
   `MachineDebugger`, or in `Analysis/` if the layer's existing `Kit.cs` pattern decides it — say
   which in the record). It owns a `TheST.Machine.Machine` for the duration of a replay and
   exposes the observations `stprobe` reads: instruction observer (`clock, opcode, pc`), optional
   Debug-only `CycleObserver`, call-range hit ring with chip timing (`SystemControlUnit.LineGeometryAt`,
   `Timers.TimerBExpiries`, `Timers.DeCounts`, `SystemControlUnit.DeRecords`), frame boundary
   digests/snapshots via the existing `FrameSnapshotProjection`, media insert at frame, 1 MiB
   memory dumps, peeks. It must call `machine.Start()`/`Engine.Run(frame * Ticks.Frame)` exactly
   as the probe does and **not** touch `TheST.Machine` sources; observers are read-only. Keep
   `MachineDebugger`'s five views and seam projections intact; the probe may use
   `MemoryView.Dump`/`CpuView` where they suffice. The debugger extension part of this ticket is
   this reusable probe (plus, if the implementer wants a seam projection, an optional
   `debug-trace` is **not** required — do not add one unless the probe needs it).
2. **`analysis-cli probe`** (`Analysis/ProbeCommand.cs` wired in `Cli.Run` and in the unknown-verb
   message; the global `--out` interception stays as it is — use `--dir DIR` for the probe's
   output directory and leave `--out` as the JSON payload file, so `Cli.Run`'s envelope contract
   stays intact). Flags mirror `stprobe` above, with `--dir` in place of `--out` at the probe
   level. The single JSON object on stdout stays the only stdout output (progress may go to
   stderr); `--peek` and `--fdc-log` therefore write files rather than printing. Writes:
   - `trace.txt` — `frame clock pc opcode` per line (lowercase hex, fixed widths, no headers);
   - `calls.txt` — `== hit N pc=… clock=… op=… ring=… line=… cyc=… lineTicks=… tbe=… dec=… der=…`
     then `  <clock> <pc> <op>` ring lines (exact stprobe format);
   - `frames.csv` — exact header above;
   - `ram-F.bin` / `ram-hit-H.bin` — raw 1 048 576 bytes;
   - `picture-F.ppm` — P6, dimensions and 3-bit-cube conversion from the probe;
   - `peek.txt` — one `peek@F ADDR: HEX` line per `--peek` entry;
   - `fdc.txt` — the FDC command-log rows when `--fdc-log` is asked;
   - `cycles.txt` — `W|R fc addr data pc=…` (Debug only).
   Returns one JSON object on stdout: `{"ok":true,"verb":"probe","frames":…,"pc":"……","instructions":…,"machineTime":…,"callHits":…,"traceLines":…}` (stable key order; no absolute
   host paths; errors `{"ok":false,"error":"…","where":"probe:…"}`, exit 1). In a Release build
   `--read-watch/--write-watch` return a named refusal (`probe: cycle watch is a Debug-build
   instrument`), not a silent no-op.
3. **Witness `check-probe`** (new check in `tools/validation-harness`, dispatched in
   `Program.cs`, row in `scripts/validate.sh`): a tiny deterministic fixture — no full braindamage
   boot needed and no external Hatari — that exercises: frame boundary + `--frames`; `--trace`
   line format/instructions for a short window; `--call-*` ring hit fields; `--ram-at` /
   `--ram-hit` file length and bytes; `--peek`; `--frames-csv` header + row count; `--picture-at`
   PPM header/dimensions; `--insert-at` swapping media (a second tiny disk that changes guest
   RAM); Release-build refusal of watch flags; and that a probe run leaves the machine's digest /
   folds untouched. Build the fixture with the harness's existing literal-PRG/disk helpers if they
   fit (or a tiny boot-sector `.st` written under the temp output dir; keep it in the check, not
   committed binary). Add its `ok` count and gate row.

### Slice B — `analysis-cli trace-diff`

One verb, pure analysis (no machine boot), JSON only (`--out` payload semantics as usual):

```
analysis-cli trace-diff --st-trace trace.txt --hatari-log hatari.log
                        [--ram-a ram-st-hit9.bin --ram-b ram-hatari-hit9.bin]
                        [--frames-csv frames.csv] [--loop-pc HEX ...] [--spin-pc HEX ...]
```

- Parse `st-trace`: `frame clock pc opcode`; parse Hatari log lines between `> trace cpu_disasm`
  and `> trace none` with `^0*([0-9a-f]{6}) ([0-9a-f]{4})`, ignoring symbol-loading lines.
- Output: `commonPrefix` instructions, `firstDivergence {index, stPc, hatariPc, stOp, hatariOp}`,
  counts per field (segment on each VBL-redirect? provide explicit `--field-anchor HEX`; or
  simplest: total instructions, per-PC counts and loop-iteration counts for `--loop-pc`, idle-spin
  counts for `--spin-pc`), and optional RAM diff `{bytes, ranges:[{start,length,class}]}` with the
  §1.4 address classes, and optional `framesCsv` scan `{rows, lagRepeats:[{frame,earlier}]}` for
  lag-4 equalling same digest. No host paths in the payload (basenames only); exit 0.
- **Witness `check-trace-diff`** (tiny inline literal traces/logs/RAM/CSV fixtures, including a
  clean match and a one-instruction divergence, each RAM class, a lag-4 repeat and a non-repeat;
  add gate row).

### Slice C — `scripts/hatari-oracle.py`

A parameterised stdlib Python driver replacing the scratch `hatari_oracle.py` / `orch*.py`:
`--hatari-bin PATH` (default the vendored build), `--sdl-lib PATH` (sets `LD_LIBRARY_PATH`),
`--tos PATH`, `--disk-a PATH`, `--disk-b PATH`, `--swap-word ADDR/VALUE` (defaults `0xF01FE`/`0xC60A`),
`--hits 3,5,9,17,33,65`, `--trace-from-hit N --trace-to-hit N`, `--out DIR`, `--timeline PATH`,
`--timeout N`. It binds/accepts the Unix control socket, runs realtime (`--fast-forward` never
used), writes `hatari-hN.bin`, trace capture, `.bmp` screenshots, and a timeline JSON; --help
documents the protocol/traps. **No gate dependency on Hatari being built**: add parser/command
unit self-check in the check row if practical, otherwise document a manual smoke run in the
after-record. (Kept out of `src/`; stdlib only.)

### Slice D — knowledge and skill capture

- **`.hermes/skills/the-st-machine-debugging/`**:
  - `SKILL.md` (name `the-st-machine-debugging`; description "Use when debugging the-st machine
    behaviour against a demo."): when to use, the loop of §1, the one-rule/two-sided-witness bar,
    traps index, pointers to references.
  - `references/process.md` — §1 expanded with commands (`dotnet-dump`, `boot --insert-at`, probe,
    Hatari protocol, diff, gates, bless).
  - `references/braindamage-map.md` — §2's demo map and the machine laws/pointers.
  - `references/tools.md` — §3 + the new `analysis-cli probe`/`trace-diff` recipes and formats.
  - `references/evidence-map.md` — `/opt/data/cache/stuck2-{440,452}/`, scratch paths, what is in
    each file and the #452/#467 reference stream names.
  - Add a row to `.hermes/skills/README.md` and refresh the profile copy under
    `~/.hermes/skills/the-st-machine-debugging` (cp -a; the README has the rule).
- **`design/machine-debugging.md`** — the process, the probe/diff/oracle architecture, output
  formats, invariants (probe observes only; no machine records/wakes/folds; no seam recursion; no
  host paths in JSON; Release watch refusal), witnesses, and the braindamage evidence summary.
  Link it from `design/`'s reading list if one exists; update `design/analysis-toolchain.md` §7
  verb list/`tools/analysis-cli` csproj comment for the two new verbs.
- **After-record**: `docs/handoffs/the-st-472-after-machine-debugging-workbench.md` with the new
  check counts, commands, any API deltas, and the manual oracle smoke result.

## 5. Traps to preserve (all real; do not re-learn them)

1. **Single-sided decodes**: `/opt/data/cache/stuck2-440/braindamage_*.st` are half-disks (boot
   them and the loader behaves differently); use the store `.msa`s or the 839 680-byte `_ds.st`.
   Store entries can be written back during a sitting — check mtimes.
2. **`boot --floppy` alone cannot swap**: use `--insert-at FRAME[:PATH]`; inserting before the
   loader's poll works, frame 2300 is the canonical number; `--insert-at F` with no path remounts
   `--floppy`'s media late. The demo spins at `$07FD54` if B is not in at the poll.
3. **Hatari is realtime-only** (`--fast-forward` loops the starfield); a run to hit 5 is ~185 s
   wall (43 s swap + ~141.5 s to first heavy field + ~1.6 s for 80 hits). Control socket commands
   need `hatari-debug`/`hatari-option` prefixes, hex `0x`/`$`; `:1` skip is invalid; `:N` fires at
   N, 2N, …; traces include ~1 070 symbol-loading lines to filter; screenshots `.bmp` only.
4. **The probe's clock is the instruction-entry `Emulator.Observer(Clock, opcode, _at)`**, in
   model ticks (4 per CPU clock). If the Engine's wake instants are in doubt, cross-check with
   `Debug` `ClockObserver`/`SingleStepBus`; the single-step corpus (317 500 / 317 500 exact-clock)
   proves the core's own timing, so extra gaps are machine-path signals.
5. **A collision is not a formula bug**: a zero-wait phase-0 answer puts `MD` at an instant where
   the video's four group-delivery records sit; `ValueAt(instant)` returns the last writer. Change
   readers first or in the same commit (`M68000.Bus.cs` and `BusDriver.cs:184`); `check-io-widths`
   `$FF9203` is the quick tell.
6. **Hangs need wall-clock guards** in the harness (`Task.Run` + timeout); a synchronous coroutine
   spin never returns and prints no FAIL line (`#434`).
7. **Do not trust an absolute owner frame/instruction count**: anchor demo-relative (7 156 fields
   after B was the owner's same field as replay 9 456). `--call-from` renumbers hits.
8. **Release vs Debug**: Debug probe ~6× slower; `CycleObserver` only exists in Debug; the
   harness says "Debug only" for `check-*` rows — that is design, not a failure.
9. **EmuTOS boot timing is a timeout machine**: desktop frame can jump ~150 frames when guest speed
   changes; re-measure `DesktopFrame`, `BusDelay`, `Delay`, etc. Do not treat them as laws.
10. **G8 and sibling load**: measure on a quiet host; a sibling building/booting inflates both
    series; quote the quiet series and the stamps; budget is 11.00 ms as of #452 (check
    `scripts/cpu-shape-check.sh`, `BootCommand.cs`, `design/validation.md` — change all three only
    on the owner's word).
11. **`runs/` bulk**: gate runs leave ~100 MB–2 GB under `runs/`; prune
    `find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete`
    before grading.
12. **No `--out`/`--failures` directory** (always a file path); `boot --frames 300` fails its
    settle cut — use 1400 for folds/G8.
13. **Line numbers from `LineGeometryAt` can differ ±4** between runs at the same clock; the
    trace's frame boundaries are not raster line 0.
14. **`M68000.PC` reads prefetch** (`$31E` when parked at `$31A`); do not diagnose a spin at the
    wrong address.
15. **A probe must be inert**: observer install/removal must not alter boot digest, folds, wake
    chains or G8; test `boot` on a probe-built tree before claiming neutrality. No host paths in
    JSON payloads; one JSON object on stdout; stable key order (analysis CLI convention).

## 6. Reading list

- Issue **#472** (this ticket); parent **#412**; the braindamage tickets **#434**, **#440**,
  **#452**, **#467** (in flight).
- `docs/handoffs/the-st-452-after-the-clock.md` (sitting 2's landing, the 4-clock rule, witnesses),
  `docs/handoffs/the-st-452-3d-flicker.md` (closing brief), `docs/handoffs/the-st-467-md-wire.md`
  (the sibling's brief), `docs/handoffs/the-st-440-after-halt-spurious.md`,
  `docs/handoffs/the-st-434-scu-sound-wait.md`; the full sitting-2 method at commit `01f457ac`'s
  `docs/handoffs/the-st-452-3d-flicker.md` §3–§7.
- `design/system-control-unit.md` §3/§5, `design/cpu-core.md` §5, `design/timers-and-events.md`
  §5, `design/blitter.md` §2–§5, `design/beam-raster.md` §2/§4, `design/crossings.md`,
  `design/validation.md` (G4/G8), `design/analysis-toolchain.md` §7/§8.
- Skills: `the-st-handoffs` (`references/fold-blessing.md`), `the-st-68000-core`,
  `the-st-host-layer`, `the-st-boot-instruments`, `the-st-perf-measurement`,
  `the-st-analysis-toolchain`.
- Sources: `src/TheST.Emulator/Debugger/{MachineDebugger,CpuView,MemoryView}.cs`,
  `src/TheST.Emulator/Analysis/{Cli,Kit}.cs`, `src/TheST.Emulator/View/FrameSnapshotProjection.cs`,
  `src/TheST.Machine/{Engine,ValueLog,Chip}.cs`, `Chips/SystemControlUnit*.cs`,
  `Cpu/M68000.{Bus,Exception,Clock}.cs`, `tools/validation-harness/{BootCommand,BlockChecks,
  TimersInterruptsChecks,CheckHostReset,CheckPhases,CheckTraceDiff?}.cs`.

## 7. Evidence map (outside scratch, stable)

- `/opt/data/cache/stuck2-440/` — `live.dmp` (heap dump at the #440 halt), `stacks.txt`,
  `cpu-engine.txt`, single-sided decodes (do not boot), `issue-3d.md`.
- `/opt/data/cache/stuck2-452/` — `braindamage_{a,b}_ds.st` (correct 839 680 B decodes);
  `sit2/ram-9455.bin`, `ram-9456.bin`; `sit2/bisect/ram-hit-{3,5,9,17,33,65}.bin`,
  `hatari-h{3,5,9,17,33,65}.bin`, `hatari-hit1.bin`, `hatari-h9-stop.bin`, `st-hit80.bin`,
  `hatari-hit80.bin`; `sit2/st-trace-9380-9386.txt`,
  `sit2/hatari-trace-hit5-hit9.log`, `sit2/heavy-path-line-geometry.txt`,
  `sit2/dl-calls-from-4000.txt`, `sit2/st-trace-calls.txt`; `trace/trace-9452-9456.txt`,
  `trace/call-lo-300-hi-31c.txt`, `trace/frames-csv-9456.csv`, `pics/g8615..g8622.png`,
  `pics/pic*.png`, `pics/rv*.png`, `hatari_oracle_timeline.txt`; `probe/` (`Program.cs`,
  `stprobe.csproj`, `lin-Program.cs`, `hatari_oracle.py`, `orch*.py`).
- `/opt/data/cache/scratch-452/` — probe copy, boot states, validate logs, later-part pictures
  (`later/picture-{9059,9808,10557}.png`).
- `/opt/data/cache/scratch-467/` — probe copy, `analyze.py`, #467 scratch.

## 8. Bar

- Debug/Release/harness builds 0 warnings / 0 errors; `scripts/check-layers.sh` PASS;
  `src/TheST.Machine` diff empty.
- `check-probe` and `check-trace-diff` PASS (red not required — they are new capability rows with
  explicit expected outputs; say so in the record), added to `scripts/validate.sh` with labels.
- `analysis-cli probe` writes the documented files and JSON; `trace-diff` returns the documented
  JSON; Release watch refusal named (recorded from the Release binary).
- `boot --frames 1400` digest/fold, the mono pair and the two wake chains unchanged by probe runs
  (quote the constants and the probe-neutral run); G8 reading on a quiet host; `scripts/validate.sh`
  PASS with stamp, `ok`/`FAIL`, G8.
- Skill and design doc committed; after-record records the commands and any deviations from the
  shapes above.
