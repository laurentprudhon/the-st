# The debugging loop, expanded — commands and witnesses

## 1. Freeze the live failure before restarting

Take the `dotnet-dump` **before** stopping or resetting the Release Host process; `dumpobj` reads
the fields with values:

- `MachineHost`: `FramesRun`, `TicksRun`/`_deadline`, `LastFrameMs`, `instructionsAtTickStart`,
  `IsPaused`, snapshot existence — proves the host loop alive or stuck.
- `M68000`: `_halted`, `_stopped`, `_busFaulted`, `_resetPending`, `_exception`/`_acknowledge`,
  `_acknowledgeLevel`, `_faultAddress`, `_sr`, `_pc` (`_au`/`_at`), `_ird`/`_irc`, `_ssp`.
- `Engine`: `MachineTime`, `Pops`, `Paused`, `StaleWakes`; `SystemControlUnit`: `_mfpLevel`,
  `_resolvedLevel`, `_vbl`; `TimersAndEvents`: `_pending`, `_enabled`, `_masked`, `_inService`,
  `_irqAsserted`.
- The RAM at PC (`_au`) is often the fastest explanation: `braindamage`'s boot code lives at
  low-RAM `$300`, matched against `braindamage_a`'s boot track at disk offset `$200` — not ROM.

```sh
DUMP=/opt/data/cache/scratch/tools/dotnet-dump
$DUMP collect -p <pid> -o live.dmp --type Heap     # ~300–375 MB, before stopping the server
$DUMP analyze live.dmp -c "dumpobj <addr>" -c exit
```

Record the table, then stop the server and keep the dump/excerpts **outside scratch**
(`/opt/data/cache/stuck2-440/`).

## 2. Turn the report into a deterministic replay

```sh
# the braindamage sitting (see braindamage-map.md for the disks)
analysis-cli probe --rom roms/emutos-1.4/etos256uk.img \
  --floppy /opt/data/the-st/store/9079582d5988370c.msa \
  --insert-at 2300:/opt/data/the-st/store/e5afa1ae565c150c.msa \
  --frames 12000 --dir runs/probe-12000 --frames-csv --no-digest
```

- Boot the store `.msa` directly or the double-sided `.st` decodes
  (`/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st`, 839 680 B) — never the single-sided
  `braindamage_*.st` in `/opt/data/cache/stuck2-440/` (half-disks: the loader behaves differently).
- The demo needs the swap: boot A, insert B at frame **2300** (after A loads and before the
  loader's poll of `$F01FE == $C60A`; with A still in it spins at `$07FD54` forever).
  `--insert-at F` without `:PATH` remounts `--floppy` late (the #290 re-insert path).
- A single disk that freezes on its own (`braindamage_a` alone did not reproduce #434) means the
  defect is a *state interaction*: write a tiny literal bench row (fake ROM + two `.st` disks, the
  shape of `check-probe`'s fixture) instead of burning full replays.
- Record the target **demo-relative** (frames after the swap, guest instructions, field number).
  An absolute owner count is not the replay's count: 24 660 frames / 161 108 754 instructions on
  the live page was the same field as the replay's 9 456 / 7 156 fields after B went in.

## 3. Compare against the oracle at a natural guest anchor

Anchor: the timer-B heavy-path entry **`$21634`** in the 3D part — one hit per field, naturally
numbered. Hatari's hit 1 (armed before boot) and the probe's global hit 1 agree; RAM is identical
at hit 1 apart from the STE DMA-sound state and stack top.

### Hatari (oracle of record, vendored 2.6.1-devel)

`scripts/hatari-oracle.py` drives the whole dance; its flags are in `tools.md`. The manual facts
you need when it breaks:

- `--machine ste --memsize 1 --cpuclock 8 --sound off --vsync off --statusbar off --confirm-quit
  off --tos roms/emutos-1.4/etos256uk.img --patch-tos off --disk-a A --control-socket <unix socket>
  --log-level info`; `LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib`, `SDL_VIDEODRIVER=dummy
  SDL_AUDIODRIVER=dummy`, isolated `HOME`. **Realtime only** — `--fast-forward` loops the AMEN
  starfield and never reaches the demo.
- The driver binds/listens on the Unix socket and Hatari connects to it. Every command needs its
  tool prefix (`hatari-debug …`, `hatari-option …`); hex needs `0x`/`$`; a bare `b` is rejected;
  do not use `--cmd-fifo`.
- Swap: poll `hatari-debug m w 0x000f01fe-0x000f0202` until the word reads `C60A`, then send
  `hatari-option --disk-a <B>`.
- Ladder: `hatari-debug b pc = $21634 :N :trace :once :file cmds.txt`. `:N` fires at hits N, 2N, …;
  `:1` is **invalid** — omit the number to hit the first match. `:trace` prints instead of
  dropping to the debugger; `:file` runs debugger commands on each hit (`savebin /path/hatari-hN.bin
  $0 $100000`). Arm a ladder (`:3 :5 :9 :17 :33 :65`) in one run.
- PC stream: at hit 5 a breakpoint runs `trace cpu_disasm`; at hit 9 another runs `trace none` +
  `savebin`. Log instruction lines match `^0*([0-9a-f]{6}) ([0-9a-f]{4})` (filter the ~1 070
  symbol-loading lines). Screenshots are `.bmp` only in this build (no libpng):
  `hatari-debug screenshot <path.bmp>`.
- Wall time on the braindamage disks: ~185 s to hit 5 (43 s to the swap, ~141.5 s to the first
  heavy field, ~1.6 s for 80 hits).

### Probe side

```sh
analysis-cli probe --rom ... --floppy A --insert-at 2300:B --frames 12000 --dir out \
  --call-lo 21634 --call-hi 21634 --call-max 80 --call-from 2300 --ring 48 \
  --ram-hit 3,5,9,17,33,65 --trace F0:F1
```

Hit numbering agrees with Hatari when `--call-from` is not used; `--call-from` renumbers the hits
from the install, so compare dumps only from the same `--call-from`.

## 4. Bisect the first divergence in bytes, then in instructions

Diff 1 MiB dumps per ladder hit, by address class (`trace-diff` classifies: `graphics` for
`[$025000,$0AA000)` and `[$0FE000,$0FF500)`; `dma-sound` for `[$0C3000,$0C3100)` and
`[$0E0000,$0E6000)`; `stack` for `>=$0FF500`; `other` otherwise):

```sh
analysis-cli trace-diff --st-trace trace.txt --hatari-log hatari.log \
  --ram-a ram-st-hit9.bin --ram-b ram-hatari-hit9.bin \
  --loop-pc 21718 --spin-pc 213D0 --field-anchor 21634 \
  --frames-csv frames.csv
```

Separate a pre-existing independent divergence (the DMA-sound player state differed from hit 1
before #452; it was a knock-on of the bus timing) from the first **symptom-class** divergence. In
the #452 ladder: 52 bytes of graphics at hit 9 (Hatari drew a diagonal edge into work buffer
`$33672`; the-st had zeros), 999 at 17, 10 418 at 33, 53 952 at 65, 78 647 total by hit 80.

Then slice the PC streams across the bracket: `trace.txt` is `frame clock pc opcode`, the clock in
model ticks (4 per CPU clock), stamped at instruction entry. In the #452 bracket the sequences
matched for **854 instructions**, then diverged at `$21722`: the-st took the VBL interrupt
(`$0C3062`) where Hatari continued the sprite loop — *timing* of an interrupt, not code. The
per-field statistics said: the-st ~6 000 instructions/field (≈290 spins at `$213D0`) against
Hatari ~10 800 (≈4 600 spins); heavy path `$21634`→`rte` 140 252 clocks of the 160 256-clock field
against Hatari's ≈83 000.

- An "ordinary instruction gap" ~1.5–2× nominal in the trace is a **machine-path signal**, not a
  core bug: the single-step corpus is the control (`cpu-tests --corpus mame` was 317 500 / 317 500,
  exact-clock 100 % throughout). Cross-check one instruction's cost with the Debug
  `ClockObserver` or a tiny `SingleStepBus` vs machine comparison before blaming the core.
- `validation-harness cpu-tests --corpus mame --clocks <file>` (a file path) gives a specific
  opcode's bus/internal clocks (`vector == 0` for the clean length), not an arbitrary-code timing
  model; `scripts/microcode-walk.py --op <hex>` walks MAME's microcode for one opcode.

## 5. Localize the mechanism in the machine, not the symptom

Read the design doc's own sentence, then the chip's await/subscription/record rules:

- **One teachable rule in the design is the fix**: #434's `ArmBurst` doc comment said RDY/BG are
  registered only while a FIFO is published; the `SoundEnabled` await passed them anyway, so a
  stale `HasRecordAfter` cursor (ignores `Instant`) made `IsCompleted` synchronously true and the
  SCU spun forever inside the coroutine while `Engine.MachineTime` froze. A hang is not a FAIL
  line: the witness needs a wall-clock timeout around a background `Task.Run`.
- **All readers of a shared wire must move together**: #467's `AckStrobe` formula touched
  `M68000.Bus.cs` and the harness's own `BusDriver.cs:184` read `MD` by instant. `check-io-widths`
  (`$FF9203: $00FF → $0000 after a store of $5A`) is the cheap collision tell; boot TOS panic (480
  exceptions, 467 bus faults, 0 interrupts) is the full one.
- **Reset and exception edges are part of the rule** (#440): MFP `/RESET` left the SCU's `MFPINT`
  level at 6 because `ResetRegisters` cleared `_irqAsserted` before `UpdateIrq` could drive it; a
  faulted interrupt acknowledge turned into `Spurious` but `_busFaulted` stayed set so
  `EnterExceptionAsync` read a double fault and halted the CPU; `M68000.Run()` returned on
  `_halted`, so `/RESET` could never revive a halted 68000. Check oracle sources
  (`Chips/mfp.c`, `newcpu.c`, Steem) for the contract.
- **A fix that changes guest speed moves calibrated fixtures, not laws**: EmuTOS's empty-drive
  probe waits out a 1.5 s or 3 s `_timeout_gpip` timeout chosen from `flopvbl`'s once-every-8-VBL
  `motor_on` latch; #452 moved the desktop frame 939→1124 colour and 929→894 mono and flipped one
  boot attempt. Re-measure `check-disk-mediach` (`DesktopFrame`), `check-palette` (`BusDelay`),
  `check-reset`, `check-timers-interrupts`, `check-assets`, `check-video-oracles`; never patch
  numbers to match memory. `dbra` is 12 clocks (48 ticks) on the four-clock bus, not 16.

## 6. Prove the mechanism with a small bench before touching the demo

Write the deterministic unit row first (red before the fix, green after) — #434's `BlockChecks`
bench, #440's `TheResetAndTheLevel` / `TheSpuriousInterrupt` / `TheHaltedPart`, #452's
`check-phases` recalculation. For a replay-only instrument, the literal fixture of `check-probe`
(a fake ROM + two literal disks) is the in-tree pattern: no committed binary, no EmuTOS boot, no
wall clock.

## 7. Verify both sides, then bless and record

- Unit/row witnesses red→green in `validation-harness`.
- Replay witnesses on the real demo: crash gone (`pc=$00031e` never reached, later parts visible),
  flicker gone (frames CSV has no lag-4 repeat), **RAM agreement with Hatari** at the ladder hits
  (post-#452: hits 1/5/9 differ by 8–15 bytes of stack residue; the sound state agreed again).
- Landing: folds and both wake chains move or stay; when they move, quote both trees and ask the
  owner's word in the same turn as the PR (`the-st-handoffs` skill,
  `references/fold-blessing.md`); measure G8 on a quiet host (11.00 ms budget as of #452, read
  `tools/validation-harness/BootCommand.cs`'s `BudgetMs` and `scripts/cpu-shape-check.sh`'s
  comment block), name which series is quiet if a sibling is building; run
  `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` on the clean committed tree;
  prune `runs/` bulk before grading
  (`find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete`);
  write the after-record, closing brief and any residue ticket (the #452→#467 pattern).
- `--out`/`--failures` take a **file** path, never a directory; `boot --frames 300` fails its
  settle cut — use 1400 for folds/G8.
- An instrument ticket passes by *not* moving the machine: quote the boot constants
  (`EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_DESKTOP` and the mono pair), the two wake-chain goldens,
  the gate stamp and G8, plus the probe-neutral run (plain `Machine` vs `ReplayProbe` on the same
  fixture: identical instructions, PC, machineTime, 1 MiB RAM and picture digest).

## Traps (numbered, with their mechanism)

1. Single-sided decodes: `/opt/data/cache/stuck2-440/braindamage_*.st` are half-disks; boot the
   store `.msa`s or the 839 680-byte `_ds.st`. Store entries can be written back during a sitting —
   check mtimes.
2. `--floppy` alone cannot swap: use `--insert-at FRAME[:PATH]`; inserting before the loader's poll
   works, frame 2300 is canonical; `--insert-at F` with no path remounts `--floppy`'s media late.
   The demo spins at `$07FD54` if B is not in at the poll.
3. Hatari is realtime only (`--fast-forward` loops the starfield); control-socket commands need
   `hatari-debug`/`hatari-option` prefixes, hex `0x`/`$`; `:1` is invalid; `:N` fires at N, 2N, …;
   traces include ~1 070 symbol-loading lines to filter; screenshots `.bmp` only.
4. The probe's clock is the instruction-entry `Emulator.Observer(Clock, opcode, _at)`, in model
   ticks (4 per CPU clock). If the Engine's wake instants are in doubt, cross-check with Debug
   `ClockObserver`/`SingleStepBus`; the single-step corpus proves the core's own timing, so extra
   gaps are machine-path signals.
5. A collision is not a formula bug: a zero-wait phase-0 answer puts `MD` at an instant where the
   video's four group-delivery records sit; `ValueAt(instant)` returns the last writer. Change
   readers first or in the same commit (`M68000.Bus.cs` and `BusDriver.cs:184`); `check-io-widths`
   `$FF9203` is the quick tell.
5b. The oracle script's paths and PC: Hatari runs with its cwd at `--out`, so `--tos`,
   `--disk-a`, `--disk-b` are resolved to absolute paths first; the breakpoint PC is formatted
   from the integer address, never re-parsed from `str(int)` (decimal text read as hex).
6. Hangs need wall-clock guards in the harness (`Task.Run` + timeout); a synchronous coroutine spin
   never returns and prints no FAIL line (#434).
7. Do not trust an absolute owner frame/instruction count: anchor demo-relative (7 156 fields after
   B was the owner's same field as replay 9 456). `--call-from` renumbers hits.
8. Release vs Debug: Debug probe ~6× slower; `CycleObserver` only exists in Debug; the harness says
   "Debug only" for `check-*` rows — that is design, not a failure. The CLI's Release refusal is
   named (`probe: cycle watch is a Debug-build instrument`).
9. EmuTOS boot timing is a timeout machine: the desktop frame can jump ~150 frames when guest
   speed changes; re-measure `DesktopFrame`, `BusDelay`, `Delay`, etc. Do not treat them as laws.
10. G8 and sibling load: measure on a quiet host; a sibling building/booting inflates both series;
    quote the quiet series and the stamps; budget is 11.00 ms as of #452.
11. `runs/` bulk: gate runs leave ~100 MB–2 GB under `runs/`; prune the bulk files before grading.
12. No `--out`/`--failures` directory (always a file path); `boot --frames 300` fails its settle
    cut — use 1400 for folds/G8.
13. Line numbers from `LineGeometryAt` can differ ±4 between runs at the same clock; the trace's
    frame boundaries are not raster line 0.
14. `M68000.PC` reads prefetch (`$31E` when parked at `$31A`); do not diagnose a spin at the wrong
    address.
15. A probe must be inert: observer install/removal must not alter boot digest, folds, wake chains
    or G8; test `boot` on a probe-built tree before claiming neutrality. No host paths in JSON
    payloads; one JSON object on stdout; stable key order (analysis CLI convention).
