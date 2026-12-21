# The instruments in the tree, and the scratch raw material

## In the tree (#472)

| instrument | where | what it does |
|---|---|---|
| `ReplayProbe` | `src/TheST.Emulator/Debugger/ReplayProbe.cs` | public, reusable replay instrument: owns a `TheST.Machine.Machine` for one replay and exposes `InstructionObserver`, `TraceObserver`, `CallHitRecorded` (ring + chip timing), `FrameCompleted` (counters, digest, snapshot, RAM, PPM, peeks), `MediaInserted`, the Debug-only `SetCycleObserver`, `Run()`, `DumpRam()`, `Peek()`, `Snapshot()`, `FloppyCommands()`, `Cpu`/`Memory`/`Video`/`Machine` views. `Dispose()` detaches the observers; it never resets the machine. |
| `analysis-cli probe` | `src/TheST.Emulator/Analysis/ProbeCommand.cs` | the verb (flags mirror `stprobe`, `--dir DIR` for outputs, `--out` stays the payload file). Writes `trace.txt`, `calls.txt`, `frames.csv`, `ram-F.bin`/`ram-hit-H.bin`, `picture-F.ppm`, `peek.txt`, `fdc.txt`, Debug-only `cycles.txt`; one JSON object on stdout: `ok, verb, frames, pc, instructions, machineTime, callHits, traceLines`. |
| `analysis-cli trace-diff` | `src/TheST.Emulator/Analysis/TraceDiffCommand.cs` | pure analysis: `commonPrefix`, `firstDivergence`, `counts` (per-PC, `--loop-pc`, `--spin-pc`), `fields` (`--field-anchor`), `ramDiff` by address class, `framesCsv` lag-4 scan; basenames only. |
| `scripts/hatari-oracle.py` | `scripts/` | parameterised stdlib Hatari control-socket driver (ladder, swap poll, trace window, per-hit RAM dumps, `.bmp` screenshot, timeline JSON, `--self-check`). |
| `validation-harness boot` | tree | the production boot/long-trace runner (`--floppy`, `--insert-at F[:PATH]`, `--frames`, `--out`, `--keep-frames`, `--probe-every`, `--trace`, `--frame-out`, `--screen-out`, `--vdi-log`, `--peek`, `--monitor`); digest/fold/G8 authority. |
| seam debugger | tree | `debug-state`, `debug-cpu`, `debug-mem`, `debug-disk`, `debug-input`, `debug-emutos` projections + `MachineDebugger`'s five views. |

### `analysis-cli probe` contract

```
--rom PATH               TOS image (default roms/emutos-1.4/etos256uk.img)
--floppy PATH            mounted at power-on
--insert-at FRAME[:PATH] swap/insert media on that frame boundary (no ':PATH' remounts --floppy)
--frames N               default 100
--dir DIR                output directory (default '.', created if absent)
--frames-csv             frames.csv: frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff
--ram-at F[,F...]        full 1 MiB RAM at frame boundaries -> ram-F.bin
--ram-hit H[,H...]       full 1 MiB RAM at call-ring hit numbers -> ram-hit-H.bin
--peek F:ADDR:LEN        peek.txt line (repeatable; FRAME decimal, ADDR and LEN hex)
--call-lo HEX --call-hi HEX --call-max N --call-from F --ring N
                         calls.txt; header: == hit N pc=… clock=… op=… ring=… line=… cyc=… lineTicks=… tbe=… dec=… der=…
--trace F0:F1            trace.txt: frame clock pc opcode (entry stamp; ticks, 4 per clock)
--no-digest              skip per-frame picture SHA (sha16 '-')
--picture-at F[,F...]    picture-F.ppm (P6, tube's committed 0RGB through the 3-bit cube)
--fdc-log                fdc.txt: the FDC command-log rows (last 120)
--read-watch LO:HI --write-watch LO:HI --watch-from F --watch-to F
                         cycles.txt: W|R fc addr data pc=… (Debug build only; Release named refusal)
```

`--call-from` renumbers hits (compare dumps only from the same `--call-from`); the Release
cycle-watch refusal is `probe: cycle watch is a Debug-build instrument`. All hex flags accept
`0x`/`$`/bare (the `--call-*`, `--watch`, `--peek` ADDR/LEN ones go through `ParseAddress`).

### `analysis-cli trace-diff` contract

```
trace-diff --st-trace trace.txt --hatari-log hatari.log
           [--ram-a ram-st-hit9.bin --ram-b ram-hatari-hit9.bin]
           [--frames-csv frames.csv] [--field-anchor HEX] [--loop-pc HEX]... [--spin-pc HEX]...
```

Hatari lines are parsed only between `> trace cpu_disasm` and `> trace none`, matching
`^0*([0-9a-f]{6}) ([0-9a-f]{4})` (noise filtered). Address classes: `stack` `>=$0FF500`;
`graphics` `[$025000,$0AA000)` and `[$0FE000,$0FF500)`; `dma-sound` `[$0C3000,$0C3100)` and
`[$0E0000,$0E6000)`; `other` otherwise. A frames-CSV lag repeat is a `sha16` equal to the row four
frames earlier (`-` never matches).

### Recipes

```sh
# a replay with the call ring, RAM at hits and the trace window
analysis-cli probe --floppy A --insert-at 2300:B --frames 12000 --dir out \
  --call-lo 21634 --call-hi 21634 --call-max 80 --ring 48 \
  --ram-hit 3,5,9,17,33,65 --trace 9380:9386 --frames-csv

# compare a bracket (hit 5 -> hit 9) against the oracle
analysis-cli trace-diff --st-trace out/trace.txt --hatari-log hatari.log \
  --ram-a out/ram-hit-9.bin --ram-b hatari-h9.bin \
  --loop-pc 21718 --spin-pc 213D0 --field-anchor 21634 --frames-csv out/frames.csv

# the oracle run (realtime; ~185 s to hit 5 on the braindamage disks)
python3 scripts/hatari-oracle.py --disk-a /opt/data/the-st/store/9079582d5988370c.msa \
  --disk-b /opt/data/the-st/store/e5afa1ae565c150c.msa \
  --hits 3,5,9,17,33,65 --trace-from-hit 5 --trace-to-hit 9 --out out --timeout 300

# the self-check (what the gate runs; no Hatari needed)
python3 scripts/hatari-oracle.py --self-check
```

### Witnesses and known pitfalls

- `check-probe` (42 `ok`, Debug harness, ~25 s): the literal fixture (a 256 KB fake ROM at
  `$00E00040` + two literal 720 KB disks) exercises every file and flag, `--insert-at` swapping
  media (disk A's sector at `$080000`, disk B's at `$080800`), the Debug cycle watch and the
  Release binary's refusal, and neutrality against a plain machine run.
- `check-trace-diff` (18 `ok`): inline literal fixtures for every output.
- `scripts/hatari-oracle.py` resolves every path to absolute (Hatari's cwd is `--out`) and
  formats the breakpoint PC from its integer value (`str(0x21634)` = decimal `136756` would arm
  `$136756` if re-parsed as hex — the first smoke run did exactly that and never fired).
- **Run the harness and the CLI from the worktree root.** `boot`, `probe` and `run` default the TOS
  image to the cwd-relative `roms/emutos-1.4/etos256uk.img`; launched from any other directory the
  boot aborts with `DirectoryNotFoundException` (the §0 `cp -a /opt/data/the-st/roms/. roms/` is what
  makes the default resolve) — or pass `--rom`/`--tos`.
### A literal fixture that needs no EmuTOS

A deterministic bench row can boot a **fake ROM** instead of EmuTOS: `Machine.LoadRom` copies the
image into the 256 KB ROM store and mirrors its first eight bytes into low RAM as the reset
vectors, so a 256 KB buffer with `SSP`/`PC` at offsets 0/4 and a hand-assembled 68000 program at
the PC runs from the first instruction. The guest can drive hardware directly: PSG port A for the
drive selects (`$BD` = side 0, drive A selected), the FDC through the device window (`$FF8606`
mode, `$FF8604` data: `0x10` sector count, `0x02` track, `0x04` sector, `0x00` command/status),
and the DMA pointer (`$FF8609`/`$FF860B`/`$FF860D` high/mid/low). Two literal `80×2×9×512` `.st`
images whose sector payloads differ make `--insert-at` swap observable in guest RAM.

- **A read with `h = 1` (keep motor) returns Record Not Found until the drive has spun to speed.**
  `Floppy.MotorOn` starts the motor and returns at once, but the drive's first index is
  `MOTOR ON + 480 ms` (`DiskDrive.SpinToSpeedTicks`), so `Search` finds no index and the read ends
  RNF. Start the motor with a Type I Restore (`0x08`, `h = 1`) and wait ~29 fields (a 6-outer
  `dbra` delay) first, or use `h = 0` (which waits six revolutions — ~60 fields).
- **Poll the FDC status in two phases**: wait for BUSY to rise, then for it to fall. A single
  "not busy" read right after the command write sees the pre-command status (the command
  coroutine has not run yet) and exits immediately, while the read lands later with unexpected
  DMA bytes.
- **Assert the guest's own bytes in RAM** — the DMA destination via `--ram-at`/`--ram-hit`/`--peek`
  against the disk's payload formula — not only that a file or a hit exists: a mistyped DMA
  address (`0x8000` for `0x80000`) passes every format row and lands nowhere.
- `--picture-at`'s PPM is the 3-bit-cube conversion (R bits 8–10, G 4–6, B 0–2, ×255/7): a 16-byte
  header plus `1024 × 758 × 3` = 2 328 592 bytes on the colour tube. The fixture's picture digest
  can differ on its very first committed field; assert the last two frames agree, not one digest
  for the whole run.

- Pitfalls preserved: `--call-from` renumbers; a Debug probe is ~6× slower (Release ∥ ~95 s to
  frame 9 400, Debug ~9.5 min — never use Debug for full replays); `--picture-at` needs a snapshot
  (the probe takes its own); line geometry ±4; `M68000.PC` is prefetch; `--frames` are harness
  tick slabs (641 024 off the raster field). The probe leaves the machine alone — `check-probe`'s
  neutrality rows and the boot constants are the witnesses.

## The scratch raw material (rescue these — outside the tree)

| tool | where | what it does |
|---|---|---|
| `stprobe` (`Program.cs` + `stprobe.csproj`) | `/opt/data/cache/stuck2-452/probe/` and `/opt/data/cache/scratch-467/probe/` | the original scratch replay probe; now superseded by `analysis-cli probe`/`ReplayProbe` |
| `lin` (`lin-Program.cs`) | `/opt/data/cache/stuck2-452/probe/` | one-file linear 68000 disassembler: `lin <ram.bin> 0 <startHex> <endHex>` (built against `src/TheST.Emulator/TheST.Emulator.csproj`, Debug) |
| `analyze.py` | `/opt/data/cache/scratch-467/analyze.py` | the #467 trace diff/census (st vs Hatari PC stream, per-field counts, RAM dump diff); superseded by `analysis-cli trace-diff` |
| `hatari_oracle.py`, `orch5.py`–`orch10.py` | `/opt/data/cache/stuck2-452/probe/` | Hatari realtime oracle drivers; superseded by `scripts/hatari-oracle.py` |

`stprobe`'s csproj pointed at an absolute worktree path — one reason the promoted probe lives in
the tree now. NEVER edit `src/TheST.Machine` to make an instrument work (ticket #472's scope: the
diff is empty).
