# The instruments in the tree, and the scratch raw material

## In the tree (#472)

| instrument | where | what it does |
|---|---|---|
| `ReplayProbe` | `src/TheST.Emulator/Debugger/ReplayProbe.cs` | public, reusable replay instrument: owns a `TheST.Machine.Machine` for one replay and exposes `InstructionObserver`, `TraceObserver`, `CallHitRecorded` (ring + chip timing), `FrameCompleted` (counters, digest, snapshot, RAM, PPM, peeks), `MediaInserted`, the Debug-only `SetCycleObserver`, `Run()`, `DumpRam()`, `Peek()`, `Snapshot()`, `FloppyCommands()`, `Cpu`/`Memory`/`Video`/`Machine` views. `Dispose()` detaches the observers; it never resets the machine. |
| `analysis-cli probe` | `src/TheST.Emulator/Analysis/ProbeCommand.cs` | the verb (flags mirror `stprobe`, `--dir DIR` for outputs, `--out` stays the payload file). Writes `trace.txt`, `calls.txt`, `frames.csv`, `ram-F.bin`/`ram-hit-H.bin`, `picture-F.ppm`, `peek.txt`, `fdc.txt`, Debug-only `cycles.txt`; one JSON object on stdout: `ok, verb, frames, pc, instructions, machineTime, callHits, traceLines`. |
| `analysis-cli trace-diff` | `src/TheST.Emulator/Analysis/TraceDiffCommand.cs` | pure analysis: `commonPrefix`, `firstDivergence`, `counts` (per-PC, `--loop-pc`, `--spin-pc`), `fields` (`--field-anchor`), `ramDiff` by address class, `framesCsv` lag-4 scan; basenames only. |
| `analysis-cli ram-diff` | `src/TheST.Emulator/Analysis/RamDiffCommand.cs` | #541: two dump files' changed bytes, pages and cells with signed deltas, byte or 16-bit big-endian word grain (`--words`), `--limit N` (0 = all). The `ramdiff.py` / animation-counter hunt of #492. |
| `analysis-cli trace-spans` | `src/TheST.Emulator/Analysis/TraceSpansCommand.cs` | #541: pairs each `--from` PC in a probe trace with the first `--to` after it; `spans`, `minTicks`, `medianTicks` (upper middle), `maxTicks`, `rows` (`{fromLine,toLine,fromClock,toClock,ticks}`), `--limit`. Measured #540's render (642 760-tick `$7AC`→`$7DC` segment; 618 896-tick render). |
| `scripts/hatari-oracle.py` | `scripts/` | parameterised stdlib Hatari control-socket driver (ladder, swap poll, trace window, per-hit RAM dumps, `.bmp` screenshot, timeline JSON, `--self-check`). |
| `scripts/hatari-shots.py` | `scripts/` | #541: the shot/RAM ladder on `hatari-oracle.py` (`--break-pc --hits --dump-hits`, a `.bmp` and a 1 MiB `savebin` at arbitrary hits, `summary.json`); the oracle side of a state-anchored compare. |
| `scripts/decode-bank.py` | `scripts/` | #541: decode one low-res screen bank of a 1 MiB dump (group-interleaved; `<palette>` an offset or 16 inline words; `--stride` 256 late-3D / 160 terrain-cloth). |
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
--state-csv              state.csv: frame,pc,instructions,video_base,va,line,cyc,w8201,w8203,w820d,w820f,w8260 (#541)
--lines-at F[,F...]      lines-F.csv: line,tick,pc,video_base,va,w8201,w8203,w8205,w8207,w8209,w820f, 313 rows from boundary F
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

### Swapping disks at a game's prompt in Hatari

`scripts/hatari-oracle.py` carries the braindamage anchors (its `--swap-word` and `--break-pc`). For a
game with no ladder yet, take the anchors from the game itself and drive the same control socket:

1. Find a RAM word that is 0 until the prompt loop starts and a fixed value while it runs:
   `analysis-cli probe --floppy A --frames 3000 --no-digest --peek 100:ADDR:LEN --peek 2975:ADDR:LEN ...`
   (`peek.txt` holds the bytes at each frame boundary; the loader's own state pointer is the usual
   candidate).
2. Start Hatari on disk A (`hatari_command_line` in the script: `--machine ste --cpuclock 8 --vsync off
   --statusbar off --sound off --control-socket`), arm
   `hatari-debug b pc = $<post-check-pc> :trace :once :file <cmds>` and poll
   `hatari-debug m w 0xADDR-0xADDR+8` for the prompt value; on the match send
   `hatari-option --disk-a <disk2>`.
3. The breakpoint's `:file` commands run **before** the breakpoint instruction executes: a screenshot
   there still shows the pre-jump screen, while `savebin` of RAM at the hit proves the guest read the
   swapped disk (the buffer holding the new payload's own marker).

### Witnesses and known pitfalls

- `check-probe` (49 `ok`, Debug harness, ~25 s): the literal fixture (a 256 KB fake ROM at
  `$00E00040` + two literal 720 KB disks) exercises every file and flag, `--insert-at` swapping
  media (disk A's sector at `$080000`, disk B's at `$080800`), the Debug cycle watch and the
  Release binary's refusal, `--state-csv`/`--lines-at` (#541), and neutrality against a plain
  machine run.
- `check-trace-diff` (34 `ok`): inline literal fixtures for every output, plus `ram-diff` and
  `trace-spans` (#541).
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

- **A head placed with `Floppy.ByteTicks` is off on a track that is not 6 250 bytes.** `ByteTicks` is
  1 024 (the cadence of a 6 250-byte track); on a 6 295-byte image the byte under the head is
  `(at − index) × length / RevolutionTicks`, so `index + pos × 1024` lands 33 bytes further on by the
  track's end (a "head 6 280" case was really byte 6 325). Place it as
  `index + (long)pos * RevolutionTicks / length`, and print the byte back with the same formula before
  drawing a boundary conclusion.
- **A scratch bench against the tree is one csproj plus a `Program.cs`** referencing
  `src/TheST.Emulator/TheST.Emulator.csproj` (like `lin` above): `DiskImageLoader.Open(path).Media`,
  `new DiskDrive(DriveProfile.Standard, media)`, `new Floppy(engine, Machine.DiskId, drive)`,
  `engine.Add(fdc); fdc.Launch(); drive.Motor(0, true)`. Two traps: `engine.Run(DiskDrive.ReadyTicks)`
  does not advance `Engine.MachineTime` when no wake exists — take the constant as `now` and run with
  increasing instants; and every `fdc.Register(...)` must be followed by `engine.Run(instant)` or the
  command coroutine never starts. `fdc.DataByteInstant(k) + 64` after the write reads byte *k* of the
  transfer; `Floppy.DataRegister` reads are the bytes the guest would see.
- Pitfalls preserved: `--call-from` renumbers; a Debug probe is ~6× slower (Release ∥ ~95 s to
  frame 9 400, Debug ~9.5 min — never use Debug for full replays); `--picture-at` needs a snapshot
  (the probe takes its own); line geometry ±4; `M68000.PC` is prefetch; `--frames` are harness
  tick slabs (641 024 off the raster field). The probe leaves the machine alone — `check-probe`'s
  neutrality rows and the boot constants are the witnesses.
- **Reading SCU register state per frame boundary and per raster line**: in the tree since #541 —
  `analysis-cli probe --state-csv` writes `state.csv` (`frame,pc,instructions,video_base,va,line,cyc,w8201,w8203,w820d,w820f,w8260`, one row per boundary: `scu.VideoBase`, `scu.VideoAddressAt(at)`, `LineGeometryAt(at)`'s line and `(at − Start)/4` clock, the five `HeldAt` bytes at `at = frame × 641 024`) and `--lines-at F` writes `lines-F.csv` (313 line rows stepped with `Engine.Run(F×641 024 + n×2 048)`; line 0 is the boundary itself). Prefer the flags over a scratch csproj; `probe.Machine.SystemControlUnit` is public if a one-off needs a field the CSV does not carry. A new `StreamWriter` added to `ProbeVerb` must also be added to that method's `finally` dispose list — one left out flushes nothing and writes a 0-byte file (the header and rows sit in the buffer).
- **That boundary is the END of its tick slab**: `ReplayProbe.Run` calls `Engine.Run(frame *
  frameTicks)`, so `--ram-at F` and the trace rows tagged `F` cover clocks `(F−1)·641 024 …
  F·641 024`, and the trace's tick 0 is not the field origin. Derive the field line from the counter
  (`VideoAddressAt` − base ÷ stride, ÷ 2 048 ticks a line) — e.g. in the late 3D section (`$FF820F =
  $30`, stride 256) a boundary reading `va = base + $2B0E` is display line 43, word 7, and its VBL
  handler ran 211.91 lines into the slab (field line ≈308.98 and the flip ≈5.8 after the wrap; the
  field line of the boundary itself is display line 43 + 63 = 106). A render whose `trace-spans`
  ticks start just after the wrap has a slab line index of ~158 for the same reason (`6538768112`
  = slab 10201 line 157.87); measure the span in ticks, divide by 512 clocks and subtract from 313
  for the headroom, never subtract the slab's line index.
- **Minting a dump at a chosen field line of one slab**: inside a `FrameCompleted` handler call
  `probe.Machine.Engine.Run((long)o.Frame * Ticks.Frame + n * Ticks.Line)` and then
  `probe.DumpRam()` / `probe.Peek(...)` for each offset `n`. `Engine.Run` takes an absolute
  instant, so the probe's own next step (a later instant) is unaffected. This is the only way to
  see a beam-timed renderer after its fills: the boundary dump is mid-draw.
- **Screen banks: decode group-interleaved, never plane-major.** A low-res bank (`$FF820F = $30`,
  256-byte stride) is 20 groups of 4 plane words per row (`row[2·(4g+p)]` = plane p, pixels
  16g..16g+15). Plane-major decoding (`plane·20 + w`) yields convincing vertical bars on both
  machines — a decode artefact that reads as "both banks have walls". Use the tree's
  `scripts/decode-bank.py` (`--stride 160` for the 320-px terrain/cloth banks, 256 default for
  the late-3D corridor; an inline palette `009,…,556` works too),
  and check the wireframe spans come out as thin diagonals before interpreting any tile.
- **A `:FILE` Hatari timing probe**: gate on a hit, let the flip's `:file` arm the next marker (a
  `:once` fires at the first execution after arming — mid-loop in a transition frame); parse
  `e HBL` as `#(\d+) \(dec\)`; progress = count of `Reading debugger commands from`. Recipe and
  measured phases in `process.md` §3. **Close the control socket right after sending the gate**
  (`conn.close()`): a `:file` breakpoint that runs a long `savebin` lets Hatari's socket thread log
  `ready control socket with 0 bytes available -> close socket`, and the driver's next send then
  tears the run down mid-chain (the chain itself lives in Hatari's command files and keeps going).
  Either close the socket once the gate is sent, or keep the `savebin`s for the last marker.
- **Hatari conditional breakpoints on a section's hook** (#540): the debugger reads memory in
  conditions — `b pc = $7b0 && ($74).l = $828 :trace :once :file cmds` (`cmds` runs `e CycleCounter`)
  fires only while the demo's vector `$74` points at the dot-sphere hook. Unconditioned, `$1280`
  (a low-memory address shared with other code) fired 44 964 times in 20 s and the log grew to
  20 MB; conditioned it fired 249 times, all in the section. Format from `hatari/doc/debugger.html`
  (§Breakpoints: `($addr).l` memory values, `&&`).
- **Hatari runs a HOG blit synchronously inside the register-write instruction.** `e CycleCounter`
  between `$1280` (the `$FF8A3C` control store) and `$1286` (the next instruction) spans 8 664
  clocks = 16 + 4 arbitration + 8 640 blit + 4 arbitration, while the-st splits it at 16 then 8 660
  (after the RTS) — compare the sums, and note the-st does not charge Hatari's 4-clock release.
- **Per-field word probe on Hatari**: one breakpoint with **no count and no `:once`** fires on
  every hit — `hatari-debug b pc = $c3062 :trace :file cmds.txt` where `cmds.txt` is `m w
  0x0000d9c4-0x0000d9ca` / `m w 0x14-0x16` / `m w 0x74-0x78` / `m w 0x922-0x924` (a word range
  prints one word per 2 bytes and its end is exclusive — `0x14-0x16` is one word; `0x74-0x78` is
  the long `$74` as hi/lo words; `0x74-0x76` would silently give only the hi word) — the log then
  carries every field's values in hit order. Parse each block from
  `N. CPU breakpoint condition(s) matched M times.` where **N is the breakpoint's index (1 for a
  single breakpoint) and M is its hit count** — key on `M`. The sample is taken at handler
  **entry** (a value this field's handler writes still reads last field's). The script is
  `scripts/hatari-fields.py` in this skill (needs the tree's `scripts/hatari-oracle.py`, so run it
  from the worktree root; `--watch 0xd9c4 --watch 0xd9c6 ...` writes `<out>/fields.json` keyed by
  hit). The first version of the recipe is `/opt/data/cache/scratch-544/hatari_fields.py`.
- **A per-frame word series from the-st** to pair with it: one `--peek F:ADDR:LEN` per frame is
  fine (e.g. 710 frames × 4 words = 2 840 flags, runs in one Release probe) — `peek.txt` is then
  the word series, and the frame boundary sits at raster line ~157.8 while Hatari's handler-entry
  probe sits at the wrap, so one event can read one frame apart on phase alone; only differences
  of 5 fields or more are load-bearing.
- **`scripts/hatari-shots.py` and ladders past ~40 rungs** (#546, filed; the fix may have landed
  since — check the script first): the 41st armed `b … :file` line was split at the socket
  (`ERROR: given file '/op' doesn't exist!`), every rung after it never fired and the run stopped at
  40 shots. Use 40-rung runs or the every-hit probe above.
- **`--picture-at F` beyond `--frames` silently writes no file** — assert the picture exists
  before drawing a comparison sheet, or a missing picture reads as "no picture".
- **Sampling the raster terms of a running machine (the three-frequency check).** A scratch csproj
  (the `lin` pattern) with `var m = new Machine(); MachineView view = m.View;
  m.SystemControlUnit.Launch(); m.Video.Launch(); m.SystemControlUnit.SyncLatchWrite(0x02, 0);`
  (0x00 = 60 Hz; mono adds `m.Video.RegisterShifter(Video.ModeRegister, 0x02, true, 0)` and
  `m.SystemControlUnit.TimingLatchWrite(0x02, 0)`), then `m.Engine.Run(t)` and read the **wires
  through the view** — `view.Wire(Wires.De) & 1`, `Wires.Blank`, `Wires.Hsync`, `Wires.Vsync`
  (`Engine.ValueAt(channel, instant)` is internal); the level flags are
  `m.SystemControlUnit.VerticalActive` / `HorizontalActive` / `Blanking`. `LineGeometryAt(t)` returns
  `(Line, Start, Ticks)` — `cyc = (t − Start) / 4` gives the CPU clock, `Ticks` the line's length in
  ticks (2 048 / 2 032 / 896). Settle three fields, walk to the next `Line == 0 && t == Start`, then
  sample every 4 ticks for one full field (313×2 048, 263×2 032, 501×896) and record the edge
  instants per wire. A transition is quantised to the 4-tick grid. Check the **wire**, not the flag:
  a level the chip tracks in a field (e.g. `_vsync`) can be cleared per line without a write and
  the wire then never falls.
- **Folds are the host's alone.** A `boot --frames 1400` writes a ~850 MB `run.digest` (both tubes);
  the harness streams it (`DigestArtifacts.WriteWords`) since one `StringBuilder` + `ToString` spiked
  4–6 GB and OOM'd with a sibling boot in flight. Prune `runs/` bulk, run the folds alone, and quote
  the parent's own reading on the same host beside G8 (a sibling gate voids it).

### Harness bench rows that read the IKBD wire (`CheckControllers`, `CheckInputView`, `ControllersCpuChecks`)

- **A command byte written to `Kbd+2` reaches the IKBD one character later.** `Char` is 40 960 ticks at
  ÷64: a bench that writes a second command 1 000 ticks after the first loses the earlier one (the ACIA
  overruns and the whole command is abandoned), and a press scheduled before `write + Char` is pressed
  while the IKBD is still in its old mode. Space command writes by at least one `Char`
  (`SendCommand(bench, 2_000 + Char, [0x12])`) and put every press/sample after `write + Char` (a write
  at `2_000 + Char` acts at ~84 000, so a press at 100 000 is safe and one at 50 000 is not).
- **`Reply`/`Await` read one byte per slot at `Char`-spaced instants, so a record queued ahead of the
  expected reply shifts every byte.** When a model change makes a new record lead — the pad's trigger
  now queues the `$F9`/`$FA` mouse record ahead of the stick `$FF`/`$FE` record and ahead of any reply
  — fix the row by **reading and asserting the lead record** (`Await` its header and two zero deltas,
  then the expected bytes), not by loosening the expectation; where the row is about the stick and not
  about the mouse line, send `$12` first (mouse off) so the trigger is only a stick record.
- **The mouse block precedes the stick block in the same `PortPass`.** One trigger press puts the mouse
  record first on the wire (`$F9 00 00` for port 1, `$FA 00 00` for port 0) and the stick record second
  (`$FF $80` / `$FE $80`); both are in the same pass, so a bench that reads two bytes and expects the
  stick header reads the mouse header instead.
- **A bench's own `Chip` reference is the model it grades**: after changing a chip, run the whole check
  (not one row) — rows that inject a trigger with the mouse on (`check-controllers` 21/22/22b, the four
  `check-controllers-cpu` benches, `check-input-view` TheStick, `check-input-inject`'s ledger) all
  depend on the record order and must be re-read and re-asserted together.

## The live probe shell as an instrument (no replay needed)

A second `TheST.Host` on another port (`--port 8081 --store <a copy of the store>`) is a live machine
you may drive: bind a browser page to it, script it over its own `/seam`, and read machine state
through the debug seam. Copy the store first and keep the owner's 8080 shell alone
(`the-st-host-layer`).

- **Fake a pad in the page**: override `navigator.getGamepads` to return one
  `{id:'Fake Pad', index:0, connected:true, mapping:'standard', axes:[0,0,0,0], buttons:Array.from({length:17},()=>({pressed:false,value:0}))}`
  and dispatch a plain `new Event('gamepadconnected')`. The page binds a fresh index to port 1 by
  itself and sends `port1 joystick`; then drive it by assigning `axes[1] = ±1` and
  `buttons[0].pressed = true` (the poller reads the object every rAF). Re-install after every
  navigation — the binding lives in the page, and the port device lives in the socket's session.
- **Hidden tab**: `document.hidden` true means no rAF, so the stick poller posts nothing while the
  projection queue still arrives and `window.theStCanvas()` frame counts stall — which reads like a
  dead poller. `cdp('Page.bringToFront')` and re-check `window.__raf`/`__sent`.
- **A second WebSocket for projections and commands**: open
  `new WebSocket('ws://127.0.0.1:8081/seam?token=…')` in the page's JS (ignore binary frames, they
  are the picture), send on open
  `{"type":"hello","id":1,"audioRate":48000,"width":800,"height":600,"extensions":""}`, then
  `{"type":"projection","id":2,"kind":"debug-input"}` or
  `{"type":"command","id":3,"name":"debug-disasm","arg":"1E630:40"}`, and read the
  `projection-answer` / `command-answer` text frames. `debug-input` is the input triage instrument
  (`bytesReceived`, `bytes[]` with `receivedAt`/`readAt`/`readingPc`, ACIA control/divisor);
  `debug-disasm <addr>:<instruction count>` and `debug-mem <addr>:<len>` (max 256) read and
  disassemble live RAM — the way to read a game's ISR or menu code without a probe run or a RAM
  dump. **`debug-disasm`'s text truncates long absolute operands** (`13F4 0000 0001 E5F5` renders as
  `move.b 0(a4,d0.w),$000001`): read the bytes back with `debug-mem` and decode them from a RAM dump
  before trusting an operand address. Post inputs on that socket directly
  (`{"type":"post","id":N,"events":[{"kind":"stick","port":1,"levels":128,"at":1}]}`,
  `{"kind":"key-down","character":" ","block":0,"held":0}` / `key-up`) when you want the seam
  tested without the page's layout resolver — a space come back as `$39`/`$B9` proves that path.
- **Static route: a cell's readers out of a `--ram-at` dump.** One probe run to the screen in
  question (`--ram-at F`), then search the 1 MiB image for the cell's address: above `$7FFF` it is a
  32-bit big-endian literal (`00 01 E5 E9` → `$1E5E9`), while low RAM uses abs.w (`$0507` inside the
  instruction, not `00 00 05 07`); count the hits, and expect a duplicated ISR to double each one.
  Find the sort of reader by its bit tests: `btst #n,abs.l` is `08 39 00 nn <addr4>`, `btst #n,abs.w`
  is `08 39 00 nn <addr2>`, a register test after a load is `08 0N 00 07`. To disassemble a window,
  cut a slice and run `analysis-cli disasm slice.bin --base <hex> --entry <hex> --text` (flags are
  space-separated — `--base=0x…` is refused): the CFG refuses an entry that is not an instruction
  boundary (`"not a 68000 instruction"`, empty rows), so **sweep the entry** — `cfg` on each even
  offset in a 0x30-byte window before the target, keep the one with the largest
  `coverage.codeBytes`, then `disasm --text` from it. That turned a raw dump into a game's input
  routine (`$13E12`: cursor in `$050C`, `$1E5E9` bits 0–3 only) and the record copier at `$3B0E`.
- **Logging the guest → IKBD commands**: `Controllers.Transmit` is in no projection. Add a temporary
  `Console.Error.WriteLine($"cmd v={value:X2} frame={Engine.MachineTime / 641024}")` there, build
  **only** `analysis-cli` into a separate output dir
  (`dotnet build tools/analysis-cli -c Release -o /opt/data/cache/scratch/acli-tmp`) so a probe
  already running out of `tools/analysis-cli/bin` keeps its loaded DLLs, run
  `probe … 2> cmd.log`, then `git checkout -- <model file>` at once. The same guard trick on
  `Tube.BorderEdge` / `Tube.EndLine` (`if (instant >= F*641024 && instant < (F+1)*641024)` print
  the line, tick, rgb, count and `BorderAt` samples) shows one frame's border table and fill
  decisions; a frame-8 000 probe is ~2.5 min, the 19 000-frame corridor ~6 min, so instrument the
  earliest section that shows the symptom.
- **Reading a scanline/picture question off `picture-F.ppm`**: P6, 1024 × 758, colour face maps
  2 ticks to a column (`tick = 2x + 1`) and rows are sampled at ~2.42 per scanline (a 313-line
  field over 758 rows). Face columns 0–55 fall outside the default crop; the crop starts at x=56
  and for low-res the view's left border is columns 56–111 (DE opens at column 112). Tally one
  column's colour across the rows (`Counter(px(70, y))`) to count how many scanlines carry another
  border tint — the counts are multiples of affected lines × 2.42 (82 palette lines → 201 of 758).
- **`capture_screenshot()` in `browser_exec` writes the same path on every call** — copy the file
  right after each capture (`shutil.copy(shot, unique)`), or every copy holds the last screenshot.

## The scratch raw material (rescue these — outside the tree)

| tool | where | what it does |
|---|---|---|
| `stprobe` (`Program.cs` + `stprobe.csproj`) | `/opt/data/cache/stuck2-452/probe/` and `/opt/data/cache/scratch-467/probe/` | the original scratch replay probe; now superseded by `analysis-cli probe`/`ReplayProbe` |
| `lin` (`lin-Program.cs`) | `/opt/data/cache/stuck2-452/probe/` | one-file linear 68000 disassembler: `lin <ram.bin> 0 <startHex> <endHex>`; superseded by `analysis-cli disasm <dump.bin> --base 0 --entry <HEX> --text` (works on a 1 MiB RAM dump) |
| `analyze.py` | `/opt/data/cache/scratch-467/analyze.py` | the #467 trace diff/census (st vs Hatari PC stream, per-field counts, RAM dump diff); superseded by `analysis-cli trace-diff` |
| `hatari_oracle.py`, `orch5.py`–`orch10.py` | `/opt/data/cache/stuck2-452/probe/` | Hatari realtime oracle drivers; superseded by `scripts/hatari-oracle.py` |

`stprobe`'s csproj pointed at an absolute worktree path — one reason the promoted probe lives in
the tree now. NEVER edit `src/TheST.Machine` to make an instrument work (ticket #472's scope: the
diff is empty).
