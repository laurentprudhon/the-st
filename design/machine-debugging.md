# Machine-behaviour debugging — the workbench, its instruments and their formats

Ticket #472 (parent #412; the braindamage chain is #434 → #440 → #452 → #467). This document is the
repository-side record of what the braindamage sessions did to find and prove three machine defects,
and the tools that session knowledge now lives in:

- the **process** — from an owner's live-host report to a deterministic replay, an oracle compare, a
  mechanism named in the machine and a two-sided witness (§1–§2);
- **`ReplayProbe`** and **`analysis-cli probe`** — the replay instrument, in the tree (§3, §4.1);
- **`analysis-cli trace-diff`** — the pure-analysis compare half (§4.2);
- **`scripts/hatari-oracle.py`** — the parameterised Hatari control-socket driver (§4.3);
- the **witnesses** and the **braindamage evidence summary** (§5–§6).

The skill `.hermes/skills/the-st-machine-debugging/` carries the same process as operating
instructions (with the commands and the traps index).

## 1. The one rule

**An instrument observes; it never moves the machine.** The probe's instruction observer and the
Debug-only cycle observer read state between instructions — they add no record, no wire write, no
wake and no fold. The replay probe is analysis/instrumentation only: `src/TheST.Machine` is not
touched (`git diff --stat <base> HEAD -- src/TheST.Machine` is empty), and a probe run leaves the
boot's digest, the two tubes' folds, the two wake chains and G8 exactly where a plain run leaves
them. `check-probe`'s neutrality section is the witness: a 58-frame fixture run through
`analysis-cli probe` and a plain `Machine` run end with identical instruction count, PC, machine
time, 1 MiB RAM and committed-picture digest.

## 2. The process

Each step exists because skipping it cost a session. The loop is the same for any "the demo does
something wrong" report, from the owner's sitting on the live host to a landed fix.

### 2.1 Freeze the live failure before restarting

The owner's report comes from the Release Host page. Take the `dotnet-dump` **before** stopping or
resetting the process; `dumpobj` reads the fields with values:

- `MachineHost`: `FramesRun`, `TicksRun`/`_deadline`, `LastFrameMs`, `instructionsAtTickStart`,
  `IsPaused`, snapshot existence — proves the host loop alive or stuck.
- `M68000`: `_halted`, `_stopped`, `_busFaulted`, `_resetPending`, `_exception`/`_acknowledge`,
  `_acknowledgeLevel`, `_faultAddress`, `_sr`, `_pc` (`_au`/`_at`), `_ird`/`_irc`, `_ssp`.
- `Engine`: `MachineTime`, `Pops`, `Paused`, `StaleWakes`; `SystemControlUnit`: `_mfpLevel`,
  `_resolvedLevel`, `_vbl`; `TimersAndEvents`: `_pending`, `_enabled`, `_masked`, `_inService`,
  `_irqAsserted`.
- The RAM at PC (`_au`) is often the fastest explanation: `braindamage`'s boot code lives at
  low-RAM `$300`, matched against `braindamage_a`'s boot track at disk offset `$200` — not ROM.

`dotnet-dump` lives at `/opt/data/cache/scratch/tools/dotnet-dump` (`collect -p <pid> -o live.dmp
--type Heap`, ~300–375 MB; `analyze live.dmp -c "dumpobj <addr>" -c exit`). Record the table, then
stop the server and keep the dump/excerpts outside scratch (`/opt/data/cache/stuck2-440/`).

### 2.2 Turn the report into a deterministic replay

A report is not a test until it boots reproducibly without the host UI:

- The braindamage disks are store entries `9079582d5988370c.msa` (A) and `e5afa1ae565c150c.msa` (B)
  under `/opt/data/the-st/store/`. **Boot the `.msa` directly or the double-sided `.st` decodes**
  (`/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st`, 839 680 B). The two `braindamage_*.st`
  files under `/opt/data/cache/stuck2-440/` are single-sided half-disks — never boot those.
- The demo needs the swap: boot A, insert B at frame **2300** (after A loads and before the
  loader's poll of `$F01FE == $C60A`; with A still in, it spins at `$07FD54` forever). The probe
  has this: `probe --floppy A --insert-at 2300:B --frames N --dir DIR`; `--insert-at F` without a
  path remounts the boot disk late (the #290 re-insert path).
- A single disk that freezes on its own (`braindamage_a` alone did not reproduce #434) means the
  defect is a *state interaction*, not necessarily missing from the demo: write a tiny bench row
  that sets the state (§2.6) rather than burning full replays. `check-probe`'s literal fixture (a
  256 KB fake ROM and two 720 KB disks) is the in-tree model of that bench.
- Record the target in **demo-relative terms** (frames after the swap, guest instructions, field
  number), not the owner's absolute frame/instruction count: his 24 660 frames / 161 108 754
  instructions was the same demo-relative field as the replay's 9 456, 7 156 fields after B went
  in.

### 2.3 Compare against the oracle at a natural guest anchor

Both emulators are deterministic. Do not compare screenshots at wall-clock times; compare **RAM
and instruction streams at the same guest instruction**, once per field.

- **Anchor**: the timer-B heavy-path entry `$21634` in the 3D part — one hit per field, naturally
  numbered. Hatari's hit 1 (armed before boot) and the probe's global hit 1 agree; RAM is identical
  at hit 1 apart from the STE DMA-sound state and stack top.
- **Hatari** (vendored 2.6.1-devel) is the oracle of record:
  `/opt/data/cache/hatari-build/src/hatari`, `LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib`,
  `SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy`, isolated `HOME`. Flags: `--machine ste --memsize 1
  --cpuclock 8 --sound off --vsync off --statusbar off --confirm-quit off --tos
  roms/emutos-1.4/etos256uk.img --patch-tos off --disk-a A --control-socket <unix socket>
  --log-level info`. **Realtime only**: `--fast-forward on` loops the AMEN starfield and never
  reaches the demo. Swap the disk with `hatari-option --disk-a <B>` when guest `$F01FE` reads
  `$C60A` (poll through `hatari-debug m w 0x000f01fe-0x000f0202`). `scripts/hatari-oracle.py`
  drives all of this (§4.3).
- **Hatari control protocol** (Hatari connects to a Unix socket the driver binds/listens on; every
  command needs the tool prefix `hatari-debug …` / `hatari-option …`; hex needs `0x`/`$`, bare `b`
  is rejected; `--cmd-fifo` is not used): breakpoint ladder
  `hatari-debug b pc = $21634 :N :trace :once :file cmds.txt`. `:N` fires at hits N, 2N, … (`:1`
  is **invalid** — omit the number to hit the first match, and `:once` removes it after that hit).
  `:trace` prints instead of dropping to the debugger; `:file` runs debugger commands on each hit
  (`savebin /path/hatari-hN.bin $0 $100000`). Arm a ladder (`:3 :5 :9 :17 :33 :65`) in one run.
  For the PC stream, at hit 5 a breakpoint runs `trace cpu_disasm`; at hit 9 another runs
  `trace none` + `savebin`. The log's instruction lines match `^0*([0-9a-f]{6}) ([0-9a-f]{4})`
  (the ~1 070 symbol-loading lines must be filtered). Screenshots are `.bmp` only in this build
  (no libpng): `hatari-debug screenshot <path.bmp>`.
- **Probe side**: `analysis-cli probe` dumps the same 1 MiB at `--ram-hit 3,5,9,17,33,65` and
  traces frames `F0:F1` with `--trace`; hit numbering agrees with Hatari when `--call-from` is not
  used.

### 2.4 Bisect the first divergence in bytes, then in instructions

For each ladder hit, dump 1 MiB of RAM from both and diff by address class (`trace-diff` does the
classification, §4.2):

| class | address range |
|---|---|
| graphics / work buffers / screen | `$025000..$0AA000` and the screen pages `$0FE000..$0FF500` |
| STE DMA-sound player state | `$0C3000..$0C3100` and `$0E0000..$0E6000` |
| stack residue | `>=$0FF500` (takes precedence over the screen pages above it) |
| other | everything else, listed separately |

Separate a pre-existing independent divergence (the DMA-sound player state differed from hit 1
before #452; it turned out to be a knock-on of the bus timing, not a separate bug) from the first
**symptom-class** divergence. The #452 ladder's first graphics difference was between hits 5 and 9:
52 bytes at hit 9 (Hatari drew a diagonal edge into work buffer `$33672`; the-st had zeros), 999
bytes at 17, 10 418 at 33, 53 952 at 65, 78 647 total by hit 80.

Then slice the instruction stream across the bracket (hit 5 → hit 9): the-st `trace.txt` (`frame
clock pc opcode`, clock in model ticks = 4 per CPU clock, stamped at instruction entry) against
Hatari's `cpu_disasm` lines — `analysis-cli trace-diff` (§4.2). In the #452 bracket the PC
sequences matched for **854 instructions**, then diverged at `$21722`: the-st took the VBL
interrupt (`$0C3062`) where Hatari continued the sprite loop. The divergence was *timing of an
interrupt*, not code:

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

### 2.5 Localize the mechanism in the machine, not the symptom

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

### 2.6 Prove the mechanism with a small bench before touching the demo

Once the mechanism is named, write a deterministic unit row first (red before the fix, green
after) — e.g. #434's `BlockChecks` bench (`Enable(at)` writes `SCNTL` bit 0, `Program`, `RunTo`),
#440's `TheResetAndTheLevel` / `TheSpuriousInterrupt` / `TheHaltedPart`, #452's `check-phases`
recalculation. A full 9 000–12 000-frame replay is the final witness, not the debugging loop.

### 2.7 Verify both sides, then bless and record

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

## 3. The replay probe's architecture

**`TheST.Emulator.Debugger.ReplayProbe`** (`src/TheST.Emulator/Debugger/ReplayProbe.cs`) sits
beside `MachineDebugger` rather than in `Analysis/`: it owns a `TheST.Machine.Machine` and the
debugger's live views (`CpuView`, `MemoryView`, `VideoView`) for the duration of a replay, the same
layer `MachineDebugger` observes from. `Analysis/` stays the offline/CLI layer — `Kit.cs`'s pattern:
the verb's parser, output writers and JSON envelope live in `Analysis/ProbeCommand.cs` as a partial
`Cli`, and `Analysis/TraceDiffCommand.cs` is the pure-analysis verb.

`ReplayProbe` is public and reusable. Its `ReplayProbeOptions` mirror the CLI flags one to one
(`RomPath`, `FloppyPath`, `Monitor`, `Frames`, `InsertAtFrame`/`InsertPath`, `PictureSha`,
`RamAtFrames`, `RamAtHits`, `Peeks`, `PictureAtFrames`, `CallLo`/`CallHi`/`CallMax`/`CallFromFrame`/
`RingDepth`, `TraceFromFrame`/`TraceToFrame`, `ReadWatch`/`WriteWatch`/`WatchFromFrame`/
`WatchToFrame`). Its observations:

- `InstructionObserver` `(clock, opcode, pc)` — the CPU's read-only instruction observer, in model
  ticks (four per CPU clock), the word read and the prefetch address (`_at`) it was read from.
- `TraceObserver` `(frame, clock, pc, opcode)` — instructions inside the configured frame window.
- `CallHitRecorded` — a `ReplayCallHit`: the hit number, PC, clock, opcode, ring count, line and
  cycle from `SystemControlUnit.LineGeometryAt(clock)` (`cyc = (clock - lineStart) / 4`, line ticks
  from the raster), `Timers.TimerBExpiries`, `Timers.DeCounts`, `SystemControlUnit.DeRecords`, the
  ring entries (the last `RingDepth` instructions) and, when the hit is in `RamAtHits`, the 1 MiB
  RAM dump.
- `FrameCompleted` — a `ReplayFrameObservation`: frame, instructions, PC, committed-field count,
  first tick, out-of-range flag, picture digest (`sha16`), pixel delta, the `FrameSnapshot`, the
  1 MiB RAM when the frame is in `RamAtFrames`, the PPM bytes when it is in `PictureAtFrames`, and
  the peeks falling on that frame.
- `MediaInserted` — the frame and path when media are inserted at a boundary.
- `SetCycleObserver` — the Debug-only `CycleObserver` `(isWrite, fc, address, data)`; a Release
  build throws `"cycle watch is a Debug-build instrument"`, and `SupportsCycleWatch` names the
  build.
- `Run()`, `DumpRam()`, `Peek(address, length)`, `Snapshot()`, `FloppyCommands(maxRows)`, `Frame`,
  `Instructions`, `MachineTime`, `Pc`, `CallHits`, `TraceLines`, `Machine`, `Cpu`, `Memory`,
  `Video`.

The frame loop is the scratch probe's own: `Machine.Start()`, then for frames 1..N
`Engine.Run(frame * Ticks.Frame)`; the observers are installed before `Start()` unless
`CallFromFrame` is positive (installed at that frame's boundary — the lazy observer). `Dispose()`
detaches the observers; it never resets the machine. `TheST.Machine` is not touched.

## 4. The instruments and their formats

### 4.1 `analysis-cli probe`

The verb parses the flags, drives `ReplayProbe`, writes the files under `--dir` (default `.`,
created if absent) and prints one JSON object on stdout. `--out` remains the CLI's payload file
(`Cli.Run`'s envelope); `--dir` is the probe's output directory. Progress goes nowhere (the run is
quiet); errors are the CLI envelope `{"ok":false,"error":"…","where":"probe"}`, exit 1.

Flags: `--rom PATH` (default `roms/emutos-1.4/etos256uk.img`), `--floppy PATH`, `--insert-at
FRAME[:PATH]` (no `:PATH` remounts `--floppy`; neither with no `--floppy` is a named refusal),
`--frames N` (default 100), `--dir DIR`, `--frames-csv`, `--no-digest`, `--fdc-log`, `--ram-at
F,F,…`, `--ram-hit H,H,…`, `--picture-at F,F,…`, `--state-csv` and `--lines-at F,F,…` (#541),
`--peek FRAME:ADDR:LEN` (repeatable; FRAME
decimal, ADDR and LEN hexadecimal — the scratch probe's own contract), `--call-lo HEX --call-hi
HEX --call-max N --call-from F --ring N`, `--trace F0:F1`, `--read-watch LO:HI --write-watch LO:HI
--watch-from F --watch-to F` (Debug only).

Files written (only the ones asked for):

| file | content |
|---|---|
| `trace.txt` | `--trace` only: `frame clock pc opcode` per instruction inside the window, lower-case hex fixed widths (`pc` 6+, `opcode` 4), no header |
| `calls.txt` | `--call-*` only: per hit `== hit N pc=… clock=… op=… ring=… line=… cyc=… lineTicks=… tbe=… dec=… der=…`, then `ring` lines `  <clock> <pc> <op>` (the last entry is the hit itself) |
| `frames.csv` | `--frames-csv`: header `frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff`, one row per frame |
| `state.csv` | `--state-csv` (#541): header `frame,pc,instructions,video_base,va,line,cyc,w8201,w8203,w820d,w820f,w8260`, one row per frame boundary — the SCU's raster state at `frame × 641 024` ticks (`video_base` = `VideoBase`; `va` = `VideoAddressAt(at)`; `line`/`cyc` from `LineGeometryAt`, `cyc` in CPU clocks; the five `HeldAt` bytes as the SCU holds them). The `sp1…sp7` scratch probe's per-frame print, in the tree |
| `lines-F.csv` | `--lines-at F,F,…` (#541): header `line,tick,pc,video_base,va,w8201,w8203,w8205,w8207,w8209,w820f`, 313 rows — the same state at every line start of the slab that begins at boundary F (`Engine.Run` stepped to `F × 641 024 + n × 2 048`; line 0 is the boundary itself, so it agrees with `state.csv`'s row F) |
| `ram-F.bin` | `--ram-at`: the full 1 048 576 bytes of machine RAM at the frame boundary |
| `ram-hit-H.bin` | `--ram-hit`: the full 1 048 576 bytes of machine RAM at the call-ring hit |
| `picture-F.ppm` | `--picture-at`: P6, `"P6\n{Columns} {Rows}\n255\n"`, three bytes a pixel from the tube's 0RGB word through the 3-bit cube (`R = ((w>>8)&7)*255/7`, `G = ((w>>4)&7)*255/7`, `B = (w&7)*255/7`); colour 1024 × 758, mono 896 × 555 |
| `peek.txt` | `--peek`: one line per entry, `peek@<frame> <addr:x6>: <UPPERCASE HEX>` |
| `fdc.txt` | `--fdc-log`: the last 120 rows of the FDC command log, `<instant> <value:x2> seq=<seq>` |
| `cycles.txt` | Debug build only: `W\|R <fc> <address:x6> <data:x4> pc=<pc:x6>` (`fc` decimal, `pc` the live prefetch PC) filtered to the watch window |

Digest/CSV semantics (the scratch probe's own): `sha16` is the first eight bytes of SHA-256 over
the committed picture's 0RGB words written big-endian, as sixteen uppercase hex digits; `-` when
`--no-digest` or before the first committed picture. `fields` and `firstTick` are `-1` before the
first picture; `pixelDiff` is the number of differing words against the previous frame's digest
bytes (`-1` on the first picture or with no digest). **`pc` is the adder at the tick sample, not an
executing address (2026-12-26, #531).** `pc` in the envelope, the `pc` column of `frames.csv`,
`state.csv` and `lines-F.csv`, and `cycles.txt`'s `pc=` are `Cpu.PC` = `M68000.PC` = `_au`, the
68000's address adder, sampled at the instant the run stopped on (`frame × Ticks.Frame` for the frame
columns — not an instruction boundary). At an instruction boundary the adder is the next word to be
fetched: the opcode is at `pc − 4`, two prefetched words behind it (a `bra.s *` parked at `$31A`
reports `$31E`; the corpus's own `pc` is the same convention, `m_au` with the opcode at `pc − 4`).
Inside an instruction the adder is the instruction stream's read position — and in the shift,
multiply and divide loops the loop's counter (`AuEqualsDataRegister`, `AuMinusOne`) — and inside an
exception entry it is the value the faulting instruction's last stream read left: the frame's writes
and the vector long are issued at their own addresses, and only the entry's closing refill sets `_au`
to the handler. A boundary `pc` can therefore name no instruction at all: the #519 counter guest
unmasked every level with only the VBL's `$70` installed, so the SCU's level-2 horizontal blank
(`$68`, raised at every line end — `design/crossings.md`) went through an unset vector cell to
`$000000`, the reset vector's own words ran as `ORI.B #$F0,D7` and an illegal opcode, and vector 4
looped back to 0 — the boundary sample read `000008` inside that entry on every frame of the run (a
per-line sweep of one frame: `000008` ×253, `000006` ×30, `000004` ×29, one real handler line).
`--trace` / `trace.txt` is the instruction stream — its `pc` is `_at`, the instruction's own address
(the corpus's `ir_addr`) — and a reader that needs the instruction address reads none of the boundary
cells: the machine's latch for it is `_at` (the decode's `AtEqualsConsumed`, at a boundary
`_au − 4`), which `ICpuView.InstructionAddress` exposes and the debugger's `next` line formats at
(#588). The readings, and the per-reader call, are
`docs/handoffs/the-st-531-after-cpu-pc-at-frame-boundary.md`.

The envelope (`ok`, `verb`, `frames`, `pc`, `instructions`, `machineTime`, `callHits`,
`traceLines`) is the only stdout output; no host path appears in it. In a Release build
`--read-watch`/`--write-watch` return the named refusal `probe: cycle watch is a Debug-build
instrument` rather than a silent no-op.

### 4.2 `analysis-cli trace-diff`

Pure analysis, no machine boot, JSON only (the verb's payload follows the usual `--out` rule):

```
analysis-cli trace-diff --st-trace trace.txt --hatari-log hatari.log
                       [--ram-a ram-st-hit9.bin --ram-b ram-hatari-hit9.bin]
                       [--frames-csv frames.csv]
                       [--field-anchor HEX] [--loop-pc HEX]... [--spin-pc HEX]...
```

- `st-trace` lines are the probe's `frame clock pc opcode` (four fields, upper/lower hex PC).
- `hatari-log` lines are parsed only between `> trace cpu_disasm` and `> trace none`, matching
  `^0*([0-9a-f]{6}) ([0-9a-f]{4})`; the symbol-loading lines and any non-matching line are
  filtered. A log with no `> trace cpu_disasm` marker is a named error.
- Payload keys, in order: `ok`, `verb`, `files` (`stTrace`, `hatariLog`, `ramA`, `ramB`,
  `framesCsv` — basenames or null), `stLines`, `hatariLines`, `commonPrefix`, `firstDivergence`
  (`{index, stPc, stOp, hatariPc, hatariOp}` or null; a missing side is null), `counts`
  (`instructions`, `perPc` `{pc, count}` ordered by count descending then PC ascending, `loops`
  and `spins` `{pc, count}` in argument order), `fields` (`{anchor, hits, leading, tail,
  instructionsPerField}` or null: the instruction count from one anchor hit to the next),
  `ramDiff` (`{bytes, ranges[{start, length, class}]}`, one range per contiguous run of one
  class), `framesCsv` (`{rows, lagRepeats[{frame, earlier}]}`: a row whose `sha16` equals the row
  four frames earlier, `-` digests never matching).
- Address classes: `stack` for `>=$0FF500`; `graphics` for `[$025000, $0AA000)` and the screen
  pages `[$0FE000, $0FF500)`; `dma-sound` for `[$0C3000, $0C3100)` and `[$0E0000, $0E6000)`;
  `other` otherwise.
- Exit 0 on success; errors are the usual envelope with `where = "trace-diff"`.

### 4.2b `analysis-cli ram-diff` and `analysis-cli trace-spans` (#541)

The two pure-analysis verbs every braindamage sitting wrote in scratch Python:

```
analysis-cli ram-diff <a.bin> <b.bin> [--words] [--limit N]
analysis-cli trace-spans --trace trace.txt --from HEX --to HEX [--limit N]
```

- `ram-diff` diffs two dumps of equal length (two 1 MiB `ram-F.bin` boundary dumps, or a `ram-hit`
  against Hatari's `savebin`): `bytes`, `grain` (`byte` or `word`), `changedBytes`, `changedGrains`,
  `changedPages` (`{page, bytes}` ordered), and `cells` (the first `--limit`, default 32; 0 = all):
  `{address, from, to, delta}` — byte cells (`from`/`to` two hex digits, `delta` signed 8-bit) or,
  with `--words`, 16-bit big-endian word cells (`from`/`to` four hex digits, `delta` signed 16-bit,
  wrapping). Unequal lengths, a lone file and an unknown option are named errors.
- `trace-spans` pairs each occurrence of `--from` in a probe trace with the first `--to` after it and
  reports `lines` (trace rows parsed), `spans`, `minTicks`, `medianTicks` (the upper middle),
  `maxTicks`, and `rows` (`{fromLine, toLine, fromClock, toClock, ticks}`; `--limit`, default 8).
  This is the instrument the #540 render was measured with: `--from 7ac --to 7dc` on
  `--trace 10200:10202` gives 642 760 ticks (the wait's 210 spin iterations 23 552 of them, the
  render 618 896 = 154 724 CPU clocks = 302.20 lines of 313). A malformed trace row is refused by
  line number; a `--from` with no `--to` after it is ignored.

### 4.3 `scripts/hatari-oracle.py`

The parameterised stdlib driver replacing the scratch `hatari_oracle.py` / `orch*.py`. Kept out of
`src/`; no packages. Flags: `--hatari-bin PATH` (default `/opt/data/cache/hatari-build/src/hatari`),
`--sdl-lib PATH` (default `/opt/data/cache/sdl-prefix/lib`, set as `LD_LIBRARY_PATH`), `--tos PATH`
(default `roms/emutos-1.4/etos256uk.img`), `--disk-a PATH`, `--disk-b PATH`, `--swap-word
ADDR/VALUE` (default `0xF01FE/0xC60A`), `--break-pc HEX` (default `21634`), `--hits 3,5,9,17,33,65`,
`--trace-from-hit N`, `--trace-to-hit N`, `--out DIR`, `--timeline PATH` (default
`<out>/timeline.json`), `--timeout N` (default 300 s), `--self-check`.

Every path is resolved to an absolute path before it is validated or handed to Hatari, because
Hatari is started with its working directory set to `--out` (a relative `--tos` or `--disk-a`
would otherwise be looked up there); the breakpoint PC is formatted from the integer address
(`str(0x21634)` is decimal `136756` — passing that text back through the hex parser arms
`$136756` and never fires). It binds and listens on `<out>/control.sock`, starts Hatari realtime
with an isolated `HOME` and dummy SDL video/audio, arms the ladder (`--hits` plus the two trace endpoints) with per-hit
`cmds-<N>.txt` files (`trace cpu_disasm` at the trace-from hit, `trace none` at the trace-to hit,
`savebin <out>/hatari-hN.bin $0 $100000` on every hit) **one rung per debugger confirmation**
(`arm_ladder`: a rung is sent only after `CPU condition breakpoint <n> …` shows in the fresh log
text — never the whole ladder in one socket burst, which Hatari reads in split chunks, #546 — and
an `ERROR:` line or a rung unconfirmed for 5 s ends the arming with an `arm-failed` event naming
it), polls `hatari-debug m w <swap-addr>-…`
every ~0.35 s and sends `hatari-option --disk-a <disk-b>` when the word matches, watches for the
last dump to appear, takes a final `.bmp` screenshot, and writes: `hatari-hN.bin`, `hatari-trace.txt`
(the lines between the markers), `hatari-final.bmp`, `hatari.log`, and the timeline JSON
(`schema`, `hits`, `ladder`, `breakPc`, `swapWord`, `diskA`, `diskB`, `swapped`, `timedOut`,
`elapsedSeconds`, `files{log, trace, traceLines, dumps, screenshot}`, `events[{t, kind, …}]`).
Exit codes: 0 ok; 1 bad argument / missing file / Hatari never connected; 2 `--disk-b` was given
and the swap word was never seen; 3 timed out; 4 the arming failed (a rung refused by the debugger
or never confirmed — the `arm-failed` event names it). `--self-check` exercises the parser and command
builders (ladder, `:1` omitted, swap-word parsing, trace extraction, realtime command line) with
no Hatari; `check-probe` runs it.

`--help` reproduces the protocol and traps (realtime only, the prefixes, `:N` semantics, hex
`0x`/`$`, the symbol-loading lines to filter, `.bmp` screenshots, the half-disk decodes).

### 4.3b `scripts/hatari-shots.py` and `scripts/decode-bank.py` (#541)

- **`hatari-shots.py`** — the shot/RAM ladder on top of `hatari-oracle.py` (`--disk-a`, `--disk-b`,
  `--break-pc HEX`, `--hits H,H,…`, `--dump-hits` subset for a 1 MiB `savebin`, `--out DIR`,
  `--timeout N`; imports the oracle module from its own directory, TOS default
  `roms/emutos-1.4/etos256uk.img` beside the script). It arms the same ladder through the oracle's
  `arm_ladder` (one rung per debugger confirmation, #546), takes `shot-hH.bmp` at each hit, and
  `ram-hH.bin` where asked; `cmds-<H>.txt`, `hatari.log` and `summary.json` document the run.
  Exit 0 ok, 3 timed out or no shot, 4 the arming failed (`arm-failed` names the rung). This is
  the oracle side of a state-anchored compare (the
  `hatari-shots.py --break-pc 0c3062 --hits 4884,6184` ladder of #492/#540).
- **`decode-bank.py <ram.bin> <baseHex> <palette> <out.png> [--rows N] [--stride N]`** — decodes
  one low-res screen bank out of a 1 MiB dump: group-interleaved (20 groups × 4 plane words per
  row, word `4g+p` = plane `p` for pixels `16g…16g+15`, big-endian), **never plane-major** (a
  plane-major decode turns the spans into convincing vertical bars on both machines). `<palette>`
  is a hex offset of 16 big-endian words in the dump (braindamage late 3D: `$20026`) or the
  sixteen words inline (`009,…,556`); `--stride` defaults to 256 (the late-3D corridor,
  `$FF820F = $30`) and wants 160 for the 320-px terrain/cloth banks (`$FF820F = 0`).

### 4.4 The machines that make the process work — what the braindamage sessions know

- **Disks**: A `9079582d5988370c.msa`, B `e5afa1ae565c150c.msa`; double-sided `.st` decodes at
  `/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st` (839 680 B, 82 tracks × 2 sides × 10
  sectors). B is inserted at frame 2300; the loader polls `$F01FE == $C60A`; the demo's own boot
  code at low-RAM `$300` matches A's boot track at offset `$200`.
- **Post-#452 timeline**: 3D part starts around frame 7729 (was 9376 on the slow bus); the old crash
  happened at frame 9456 / 82 937 682 instructions (`pc=$00031e`); after the fix a 12 000-frame
  replay passes 159 313 097 instructions (`pc=$0ffc40`) and reaches "ORDER UTOPOS® NOW!" (frame
  9808) and the fire fractal (frame 10557).
- **Frames**: 1 line = 512 CPU clocks = 2 048 ticks; 1 field = 313 lines = 641 024 ticks = 160 256
  clocks; 1 CPU clock = 4 ticks. Harness "frames" are tick slabs of 641 024 offset from the raster
  field; probe frame boundaries are not raster line 0. `LineGeometryAt` line numbers can disagree by
  ±4 between runs for the same clock.
- **Timer B**: MFP timer B is in event-count mode on DE edges: `TBCR` ($FFFA1B) = `$08` (event count
  on DE edges, AER bit 3 selects the edge); `TBDR` ($FFFA21) `$19` (25) armed by the VBL
  continuation `$215E2`, then `$02` by `$21606`. Per field: `DeRecords` +400 (200 lines × 2 edges),
  `Timers.DeCounts` +200, `Timers.TimerBExpiries` +75.
- **Interrupt vectors**: VBL = vector `$70` → `$0C3062` (STE DMA-sound player; tail-jumps via
  vector `$74` → `$215E2`, which sets `usp=$21760`, arms timer B and `rte`s). Timer B = vector
  `$120` → `$21606` then `$2161E` (light: writes 4 palette words from `(usp)` to `$FF8240/$FF8244`,
  advances `usp` 8; when the word at `(a0)` is negative → heavy path `$21634`). The heavy path sets
  `sr=#$2300` at `$21636`, so VBL and further timer-B light interrupts fire *inside* it.
- **Heavy path ("frame job")**: `$21634` → `$21684 bsr $22930` → `$21688 movem` → `rte`, entered
  at raster line ≈236–240, cycle ≈98–110. Post-#452: 83 276 clocks; loop iteration 568 clocks; VBL
  at +36 904 clocks and 1 181 instructions into it (Hatari 1 236). Job pieces: `$21650 movem`,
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
- **Sitting-1 crash chain (gone after #452)**: heavy path line ~236 of field 9455 → DL runs its 2
  visible faces → `rte` at clock 6 060 922 456 (field 9456) → main resumes mid-VM at `$1bd8` → a
  `$7FFE rts` pops `$2299C` with `$D0=0`, `$229A8=$2206C` → `$229A0 subq` → `$FFFF` → loop re-enters
  at `$22962`, reads the vertex table as a 7th record → `$22970 move.l 0(a1,d0.w),d0` with
  `d0=$FFE1` → odd EA `$2204D` → address error (vector 3 = `$302` catch-all) → `STOP #$2300` → wake
  falls into `$306` (clears palette with entry 0, `sr=#$2700`, `BRA.S *` at `$31A`).
  `M68000.PC` reads `$00031E` in the parked `BRA.S *` at `$31A` (prefetch adder).
- **Flicker witness (sitting 1, gone)**: per-field digest CSV over 8300..9310 showed 51 fields
  repeating the digest of the field 4 earlier (gaps mostly 9–12); pictures 8616 filled cube → 8618
  outlines only → 8620/8621 repeat 8616/8617 → 8622 resumes. Post-fix the sequence advances
  8615/16/17 → 8622/23/24 in six fields (new fields 7207–7212) and no lag-4 repeat remains.
- **Work-buffer ring**: table `$247AE` longs; `base = table[i]`, buffer = `base+12`, stride `$177C`
  (6 012 = 12-byte header + 6 000-byte buffer); `$21698` = current base, `$2168E` = current base+12
  (blitter dest); `$21692` = 6×hit, `$21696` = 4×hit (word counters).
- **Sound DMA**: `$C30F0` current sound-DMA pointer, `$E097A` (the-st) / `$E0A74` (Hatari) tilted
  sample buffer; the state differed from hit 1 before #452 and agreed after the bus fix.

### 4.5 The machine laws the chain landed (and the traps beside them)

- **#434**: a wait must subscribe to RDY/BG only while a burst FIFO is published; `HasRecordAfter`
  ignores `Instant` and `IsCompleted` ORs all subscribed wires. A synchronous spin keeps `Engine.Run`
  inside `DrainInstant → Execute* → continuation.MoveNext()`; `MachineTime` freezes and the SCU's
  own `guard > 2000` only covers `while (due <= Clock)`, not the outer loop.
- **#440**: MFP `/RESET` must drop the SCU's MFP interrupt line (don't clear `_irqAsserted` ahead of
  `UpdateIrq`); a faulted interrupt acknowledge becomes vector 24 spurious without reading as a
  double fault; a halted 68000 must wait on `Wires.Reset` so `/RESET` can revive it.
- **#452**: `AckStrobe` answers on the CPU clock's 4-tick grid one full bus cycle (16 ticks = 4
  clocks) after the assertion. It first landed on the external-slot grid, where a phase-0 assertion
  cost 6 clocks because the shared `MD` wire collides with video group deliveries at phase 0 mod 16;
  **#467** (landed after this workbench's writing, PR #474) reads `MD` by sequence in the CPU and
  the harness `BusDriver` and puts the formula on the 4-tick grid — the external-slot grid is no
  longer load-bearing (`design/system-control-unit.md` §3/§5, `design/cpu-core.md` §5,
  `design/timers-and-events.md` §5, `docs/handoffs/the-st-467-after-md-wire.md`).
- **#531**: a tick-boundary `Cpu.PC` sample is the adder at that instant, never an executing address:
  opcode + 4 at an instruction boundary, the stream's read position (or a shift/mul/div loop count)
  inside an instruction, the faulting instruction's leftover inside an exception entry. `probe`'s
  `pc` reading `000008` on the #519 counter guest was a vector-4 illegal-instruction entry after an
  unhandled level-2 HBL (`$68`) — the guest's own `move.w #$2000,sr` with no `$68` handler — while
  the level-4 VBL handler counted from the storm (mask 2 < 4: the counter row was true). The fixture
  now masks level 2; `CpuView.NextInstruction` formats at the view's `InstructionAddress` (`_at` —
  `ICpuView.InstructionAddress`, #588), not at `Cpu.PC`.

## 5. Witnesses, invariants, and the bar

Invariants the code and its witness hold:

- the probe observes only — no record, wire write, wake or fold; `src/TheST.Machine` diff empty;
- no seam recursion (the probe lives in `TheST.Emulator.Debugger`, beside `MachineDebugger`;
  `MachineDebugger`'s five views and seam projections are untouched; no `debug-trace` projection
  is added);
- one JSON object on stdout, stable key order, no host paths; errors are the envelope with exit 1;
- the Release cycle-watch refusal is named, never a silent no-op.

Witnesses (`scripts/validate.sh` rows, Debug harness):

- **`check-probe`** — 49 `ok`, ~25 s (#541 added five rows for `state.csv`/`lines-F.csv` — the
  header, the per-row format, the row that agrees with the envelope, the 313 line rows at
  `5×641024 + n×2048`, line 0 equal to `state.csv`'s frame 5 — and two for the `scripts/` parse of
  `decode-bank.py` and `hatari-shots.py`): one literal fixture (a 256 KB fake ROM whose reset vector
  points at a 370-byte guest program; two literal 720 KB `.st` disks whose sector 2 payloads
  differ). The guest starts the drive motor, reads track 0 side 0 sector 2 to `$080000`, waits, and
  reads it again to `$080800` after the `--insert-at 38:<disk B>` boundary, then loops incrementing
  `$0E0000` (outside the displayed bitmap, so the picture is truly static; #467 moved it from
  `$000506`, whose carries turned six pixels of a 16-pixel group). Rows cover the envelope and its key order, `frames.csv`, the trace window and format,
  the call ring's header/entries/chip counters, RAM dumps, peeks, PPM pictures, `--insert-at`
  swapping media, `--call-from` late install, the Debug cycle watch and the Release binary's
  refusal, the `ReplayProbe` public surface, neutrality against a plain `Machine` run (identical
  instructions, PC, machine time, 1 MiB RAM and picture digest), and `scripts/hatari-oracle.py
  --self-check`.
- **`check-trace-diff`** — 34 `ok`: the clean match with noise filtered, a one-instruction
  divergence (opcode, PC, short stream), per-PC/loop/spin counts, the field anchor, the RAM diff
  in every address class, the frames-CSV lag-4 repeat and non-repeat, `ram-diff` (#541: two literal
  dumps, byte and word grain, the signed/wrapped deltas, `--limit`, the pages, its three errors),
  `trace-spans` (#541: two paired spans, the tick statistics, `--limit`, its two errors), and the
  error envelopes.
- **The probe changes no machine source**: `src/TheST.Machine` diff empty. The tree's folds are the
  ones **#467's bless** set (`EXPECT_DIGEST=90dd15a9`, `EXPECT_STREAM=d9c67e7d`,
  `EXPECT_DESKTOP=1121`, `EXPECT_MONO_DIGEST=f51dbedf`, `EXPECT_MONO_STREAM=fd8dcfd0`,
  `EXPECT_MONO_DESKTOP=891`; `boot-scu-wakes` / `boot-mfp-wakes` at 7 134 899 / 218 858 wakes) —
  moved by the 4-clock answer grid, not by the probe: #472's own gate read `654642d0… / 7288a4c4…`,
  desktop 1124 / 894 before that landing. `check-probe`'s neutrality section is the probe's own
  witness that attaching the instrument moves none of the state it reads.

## 6. Evidence map (outside scratch, stable)

- `/opt/data/cache/stuck2-440/` — `live.dmp` (heap dump at the #440 halt), `stacks.txt`,
  `cpu-engine.txt`, single-sided decodes (do not boot), `issue-3d.md`.
- `/opt/data/cache/stuck2-452/` — `braindamage_{a,b}_ds.st` (correct 839 680 B decodes);
  `sit2/ram-9455.bin`, `ram-9456.bin`; `sit2/bisect/ram-hit-{3,5,9,17,33,65}.bin`,
  `hatari-h{3,5,9,17,33,65}.bin`, `hatari-hit1.bin`, `hatari-h9-stop.bin`, `st-hit80.bin`,
  `hatari-hit80.bin`; `sit2/st-trace-9380-9386.txt`, `sit2/hatari-trace-hit5-hit9.log`,
  `sit2/heavy-path-line-geometry.txt`, `sit2/dl-calls-from-4000.txt`, `sit2/st-trace-calls.txt`;
  `trace/trace-9452-9456.txt`, `trace/call-lo-300-hi-31c.txt`, `trace/frames-csv-9456.csv`,
  `pics/g8615..g8622.png`, `pics/pic*.png`, `pics/rv*.png`, `hatari_oracle_timeline.txt`; `probe/`
  (`Program.cs`, `stprobe.csproj`, `lin-Program.cs`, `hatari_oracle.py`, `orch*.py`).
- `/opt/data/cache/scratch-452/` — probe copy, boot states, validate logs, later-part pictures
  (`later/picture-{9059,9808,10557}.png`).
- `/opt/data/cache/scratch-467/` — probe copy, `analyze.py`, #467 scratch.

The #452 sitting-2 method in full is in `docs/handoffs/the-st-452-3d-flicker.md` at commit
`01f457ac` §3–§7; the destructions are indexed in `.hermes/skills/the-st-machine-debugging/`.

## 7. What is not built here

- The seam's page does not gain a replay verb: the brief explicitly does not ask for a
  `debug-trace` projection, and the probe is the Emulator's reusable instrument (`ReplayProbe`) plus
  its CLI door.
- The oracle script needs a built Hatari and the owner's disks to run an end-to-end compare; the
  gate only runs its parser/command self-check. Its real smoke run is in the #472 after-record.
- `analysis-cli probe`'s JSON is the summary envelope only; the per-frame observations are the
  files (`frames.csv`, `trace.txt`, `calls.txt`) and the Python/C# API is `ReplayProbe`.
