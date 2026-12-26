# The debugging loop, expanded — commands and witnesses

## 0. The owner's sitting — serve the page, then reproduce each sentence headlessly

The owner tests the demo and the games on the host page; the sitting starts with the page served
from the tree's own Release build, and each sentence he reports becomes a headless replay.

```sh
cd /opt/data/the-st
dotnet build src/TheST.Host -c Release -v q -nologo
(DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
 DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
 exec src/TheST.Host/bin/Release/net11.0/TheST.Host --port 8080 --store /opt/data/the-st/store \
 > /opt/data/cache/scratch/the-st-host-8080.log 2>&1) &
sleep 2
cat /opt/data/cache/scratch/the-st-host-8080.log   # `open http://127.0.0.1:8080/?token=<hex>` on 0.0.0.0
curl -s -o /dev/null -w '%{http_code}\n' 'http://127.0.0.1:8080/?token=<hex>'   # 200; without token 403
```

- **Run it from the tree root**: the default image (`roms/emutos-1.4/etos256uk.img`), the keyboard
  layout and `--store` are cwd-relative, and `ui/` must sit beside the binary (the csproj copies it
  on build). `--store /opt/data/the-st/store` is the store the page's disk selector reads; its
  `spool.json` names the entries.
- The printed token is the only gate — give the owner the URL with it; no token, 403.
- Keep the process alive across turns (`background=true, persist_on_release=true`). When he says
  stop: `kill <pid>`, then confirm the port is free (`ss -ltn | grep 8080` or
  `cat /proc/net/tcp | awk '$2 ~ /:1F90$/'`) before answering "stopped".
- The store's images are the same files the headless probe takes (`--floppy`): a screen or FDC
  symptom is `analysis-cli probe --floppy … --frames N --frames-csv --fdc-log --picture-at F,…`;
  a halt or a prompt is the harness `boot --frames N --floppy … --out … --frame-out …`.
- A report of several symptoms is **N tickets + N briefs** (`the-st-handoffs`: one per finding, his
  sentence verbatim, the measurement taken before filing; when the finding is a regression, the
  bisect of §2.5 first if it is cheap).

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

## 2.5 Bisect a boot witness across landings — build the candidate tree, run the same boot

When a witness that was green on an earlier tree (a game boot that reached a prompt or a splash)
fails on `origin/main`, the culprit is a landing. Bisect by building candidate trees in detached
worktrees: each candidate is ~3 min (30 s Release harness build + the boot).

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
P=/opt/data/the-st-wt/<name>; S=/opt/data/cache/scratch-<n>
git -C /opt/data/the-st worktree add --detach "$P" <candidate-sha>
cd "$P"
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/   # a detached worktree has none: boot dies in DirectoryNotFoundException
dotnet build tools/validation-harness/validation-harness.csproj -c Release -v q -nologo
time tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 15000 \
   --floppy /opt/data/the-st/store/<disk>.stx --out "$S/boot" --frame-out "$S/boot.ppm"
tail -2 "$S/boot/probes.log"
grep -E '^(frames_run|pc|bus_faults|disk_commands)=' "$S/boot/run.state"
```

- Pick candidates at **landings**: `git log --oneline --first-parent origin/main -- src/TheST.Machine`
  lists the merges/fixes that touched the machine. When a range's only Machine diff is one
  function, the culprit is named without another build: `git diff --stat <a> <b> -- src/TheST.Machine`
  and `git show <commit> -- src/`.
- Quote the same four fields from every candidate (`frames_run`, `pc`, `bus_faults`,
  `disk_commands`) and use the same `--frames` on each, or the comparison means nothing.
- **Read a halt from `probes.log`, not `run.state`**: the harness stops the run at the HALTED
  frame and `run.state` can still read `cpu_state=running` (its `frames_run` is the stopped frame).
  The line to quote is `frame N  HALTED  halted at pc=XXXXXX sp=XXXXXXXX t=…`.
- Measured cost: `boot --frames 15000` = 2 m 25 s Release; a 6 000-frame probe = 1 m 47 s; an
  8 500-frame probe = 2 m 30 s.
- **A timing landing is a regression of every protected-loader witness.** The gate has no replay
  witness for a game: a change to the bus answer rule (or any guest-speed change) can halt a fixed
  game again while `check-fdc`, `check-phases`, `check-bus` stay green. Re-run the boot witnesses
  of the earlier fixes (`Gods disk 1 → "PLEASE INSERT DISK 2"`, `Xenon II disk 1 → the splash`,
  `braindamage → past the 3D part`) on the branch and quote their numbers beside the passing tree.

### Comparing two candidate trees when the halt is inside decrypted code

- **A bisect names the landing whose change exposed the symptom, not the guard at fault.** If the
  named landing corrects timing against the manual/oracle (an answer rule, a slot grid), the
  landing is right: the same guest instructions now arrive at a different phase of a device
  handshake / interrupt window, and a condition that happened to hold before now fails. Read the
  code path the new timing reaches (the handler and its device registers), never revert the
  timing rule to restore the old behaviour.
- **Frame-boundary RAM dumps are not comparable across two trees mid-loader.** An instruction-
  counted delay loop makes the loader stage start hundreds of frames apart between the two bus
  speeds (9 934 vs 10 187 on Gods); a dump at the same frame number shows different stage
  progress. Compare at the matching stage, on the first differing decrypted byte, or after a
  decrypted stage has finished.
- **A raw instruction-stream diff across trees produces false divergences.** Delay loops (`dbra`)
  iterate a different count at the new speed, OS interrupt handlers land inside the trace handler
  at different points, and trace loops come in different trip counts. Filter the trace handler
  band and the interrupt-handler blocks, collapse repeated runs, and diff the **per-PC opcode
  history** (the sequence of distinct opcodes each address ever executed): the first address whose
  history differs is the first wrongly decrypted/executed instruction (`$0457a2`: `4def` vs `2092`).
- **When the machine and the harness are both suspect, log the chip seam in a throwaway worktree.**
  Add temporary `Console.Error.WriteLine` lines at the register writes and the DMA/burst sites
  (`INSTR WIN/MODE/CMD/DMAADDR/BURST` with tick, address, value), build only
  `tools/analysis-cli` Release, run `probe --frames N --dir O 2> O/instr.log`, read the events
  around the failing frame, and `git checkout --` the instrumented files before any commit (logs
  outside the checkout). This settles in one run what a trace diff cannot: whether the guest-visible
  data is identical between trees (it was: identical disk bytes) and which writer produced the
  divergence (bursts after a cancel, `0x0505` for 2 914 words).
- **A level published as two records needs its published span, not a handshake query.** When a
  model publishes a request level with `Request(true, start)` / `Request(false, end)` and also
  exposes a `DataRequest(now)` handshake computed from byte positions, `DataRequest` is false in
  the gap after a block was taken and before the next byte is due. Any cancel/clear (`Force
  Interrupt`, a new command, `/RESET`) must release the level whenever `now` lies inside
  `[start, end)` (the falling instant stored beside each publish site), and the falling record
  must be dated at the cancel instant — a serving coroutine that wakes on the falling record and
  carries no per-block transfer re-check otherwise drains the dead transfer at bus speed into
  memory.
- **Prove a new row can fail by reverting only the model file:** `git diff <file> > fix.patch;
  git checkout -- <file>; dotnet build; run the check (expect the FAIL); git apply fix.patch`.
  Add the unit row on a signal-recorder seam: take one byte at its own instant (handshake idle),
  cancel inside that gap, assert the level at the cancel instant is down. Make the recorder answer the
  level **at an instant** (the last record dated at or before it), not the last record appended: a cancel
  record and a field-end record at the same instant reorder, and "last record wins" lets the new row
  pass on the broken tree.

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
  `hatari-option --disk-a <B>`. Another title's swap word is found below. **The oracle's own source
  is readable in the shared clone** (`/opt/data/the-st/hatari/src/floppies/stx.c`, `.../src/fdc.c`;
  Steem SSE in `/opt/data/the-st/steemsse-V4.2.0_R10/`; the built binary is the script's default
  `/opt/data/cache/hatari-build/src/hatari`) — a fresh worktree has no `hatari/`, read it from the
  main clone: `STX_BuildStruct`, `FDC_NextSectorID_FdcCycles_STX` and `STX_GetSectorData` settle
  questions about `bitPosition`, sector order, timing and index wrap without a run.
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
- **Swapping for a game that is not the demo**: the swap word (`0xF01FE/0xC60A`) is braindamage's
  own poll. For another title find the loader's state word first: `analysis-cli probe --floppy A
  --frames N --no-digest --peek F1:ADDR:LEN --peek F2:ADDR:LEN ...` (several peeks in one Release
  run) shows an address that is 0 before the prompt and takes a distinct value once the prompt is
  up (e.g. a pointer into a buffer). Poll it with `hatari-debug m w 0x<addr>-0x<addr+8>` (output
  `000426E2: 0006 760e 0000 0040` — match the leading word(s)), send `hatari-option --disk-a <B>`
  on the match, and witness "left the prompt" with a breakpoint on the instruction *after* the
  loader's signature check (`hatari-debug b pc = $<after-check> :trace :once :file cmds.txt`). A
  `:file` runs before that PC executes, so a screenshot taken there still shows the prompt — dump
  RAM at the hit and read the loaded payload from it instead. A custom socket driver reusing the
  oracle's helpers is ~60 lines in scratch; the script's own `--swap-word <addr>/<value>` works
  when one word is distinctive enough.

### Anchoring the sections after the 3D part

From the 3D part on the timer-B heavy path is not the anchor: use the **VBL handler `$0c3062`**
itself — one hit per field in the-st from frame 6 217 (the-st frame = hit + 6 216). Hatari's ladder
is the same `b pc = $0c3062 :N :once :trace :file cmds`; the `:file` takes the screenshot
(`hatari-debug screenshot <path.bmp>`), a RAM dump (`savebin /path/ram.bin $0 $100000`) and register
reads (`m w 0xff8205-0xff8209`) at the hit.

- **The hit drifts from the demo frame — anchor on demo state.** Hit 2 284 ↔ frame 8 500 is exact
  (RAM agreement) and 15 000 still agrees in state, but at the `$0A` screen-bank phase (~18 160)
  Hatari's hit 11 884 is the-st hit 11 944–11 951: ~60 handler executions apart. A late
  "hit H ↔ frame H + 6 216" comparison pairs frames ~60 apart. Anchor on the screen-bank phase
  (`HeldAt($FF8201)`) or the video counter read at the flip, never on hit arithmetic; the late
  section's RAM is static across fields, so a RAM diff cannot pin the anchor there either.
- **Hatari's `e VBL` / frame number is not the demo frame.** `e VBL` read 19 019 at hit 12 784:
  Hatari fires thousands of VBL interrupts before the demo's handler first runs (6 235 here), and
  the offset drifts with the boot.
- **Hatari's `screenshot` cannot show a scanline palette.** It converts the ST screen with the
  palette current at capture; a per-scanline split section's BMP colours are the palette after the
  field, not what the beam painted (the BMP at hit 12 784 held three greys absent from the shared
  `$2F760` ramp). Compare geometry; take colours from the-st's tube `picture-F.ppm` (3-bit-cube
  caveat) only.
- **A frame-boundary RAM dump can catch a beam-timed renderer mid-flight.** A section that draws
  while the beam scans it (finish line ≈105, probe boundary field line ≈96) reads sparse there —
  dump at a field end or read the picture instead of concluding a failed draw.
- **Does the routine line up?** Compare what both machines read at the same named point: both leave
  the `$FF8207 == $75` wait at display line ≈117 with `$FF8205/07/09 = $09/$75/$00`. A matched read
  with a mismatched picture points at what a **store** does (here `$FF8207`), not at the read path.

#### A one-frame timeline in Hatari (gate a hit, then arm markers from the flip)

A `:once` breakpoint fires at the first execution after arming — in a transition frame that can be
mid-loop. Gate on the `$0c3062` hit and let the flip's `:file` arm the next marker so the pair is
one frame of the section loop:

- `c_hit.txt` (the gate's `:file`): `b pc = $255ca :once :trace :file c_flip.txt` (the loop's own
  flip PC — for the late 3D section `$255CA`).
- `c_flip.txt`: `e HBL` / `e LineCycles` / `e FrameCycles` / `e VBL` / `m w 0xff8205-0xff8209`,
  then `b pc = $20b02 :once :trace :file c_wait.txt` (the wait-loop entry = the drawing done) and
  chain the subq (`$20B48`) / palette (`$20B7C`) / XOR blit (`$25598`) / next flip the same way.
- Parse the output: `e HBL` prints `= %101 (bin), #5 (dec), $5 (hex)` — match `#(\d+) \(dec\)`;
  the `:file` output goes to the Hatari log and each block starts `Reading debugger commands from
  '…c_X.txt'` (count those for progress; counting `HBL =` never matches).
- Display line in Hatari = `HBL − 62` (display line 117 = HBL 179); the handler entry is HBL 0 /
  cycle 136, the flip HBL 5 / cycle ≈456. Steady frame at gate hit 12 100 (VBL 18 336): flip HBL 5
  cyc 456, wait entry HBL 126 cyc 232, subq1 HBL 180 cyc 444, first palette write HBL 181 cyc 76,
  XOR blit HBL 262 cyc 444, next flip HBL 5 cyc 460.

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

- **A rule that changes when a register store takes effect re-bases the benches that stored it.** The
  video-base latches are read at the field's wrap only, so every `check-*` that drove the bus wrote
  `$FF8201/03/0D` at instant ≈0–5 and asserted at line 63 of the same field: grep the harness for the
  register's writes (`0xFF8201`, `SetVideoBase`, `Base(`) before landing and expect ~5 rows to need
  `write the latches before the machine runs` (Launch reloads; `CounterChecks.Bench` launches at its
  first `RunTo`, `CheckBeam.Bench.Setup` and its row 8 write before running, `CheckView` already did)
  or `read one field later` (50 Hz 641 024 ticks, 60 Hz 263×2 032 = 534 416, mono 501×896 — the
  `IoPollChecks`, `RegisterChecks`, `IoWidthChecks`, `VideoOracleChecks` rows). `validate.sh` runs
  checks the seven quick readings do not, so run it before calling the re-basing complete.
- **The witness for a base-latch rule** reads the counter in the field of the store and the field
  after it: `check-counters` `TheVideoBaseLatches` (write `$030000` at line 5 → the field's counter
  still on the reloaded base; the next field's wrap on the new one).

## 7. Verify both sides, then bless and record

- Unit/row witnesses red→green in `validation-harness`.
- Replay witnesses on the real demo: crash gone (`pc=$00031e` never reached, later parts visible),
  flicker gone (frames CSV has no lag-4 repeat), **RAM agreement with Hatari** at the ladder hits
  (post-#452: hits 1/5/9 differ by 8–15 bytes of stack residue; the sound state agreed again).
- Landing: folds and both wake chains move or stay; when they move, quote both trees and ask the
  owner's word in the same turn as the PR (`the-st-handoffs` skill,
  `references/fold-blessing.md`); measure G8 on a quiet host (budget: the owner's ruling — read
  `scripts/cpu-shape-check.sh`'s `G8_BUDGET` and `tools/validation-harness/BootCommand.cs`'s
  `BudgetMs`; 11.50 ms after the answer-rule landing), name which series is quiet if a sibling is building; run
  `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` on the clean committed tree;
  prune `runs/` bulk before grading
  (`find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete`);
  write the after-record, closing brief and any residue ticket (the #452→#467 pattern).
- `--out`/`--failures` take a **file** path, never a directory; `boot --frames 300` fails its
  settle cut — use 1400 for folds/G8.
- **One 1400-frame boot at a time, and read the boot's log when `run.state` is missing.** A fold boot
  writes an ~850 MB `run.digest` (colour ~1 GB) and serialising it has peaked at 4–6 GB: on a 15 GB host
  a sibling boot in flight makes the boot die at the artefact write after the run itself succeeded
  (`grep: …/run.state: No such file`; the log shows the `OutOfMemory` at `DigestArtifacts`, and a
  `--frames 200` boot of the same tree runs). Not a machine failure — run fold boots alone, and stream a
  large artefact into a writer rather than building one string.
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
    quote the quiet series and the stamps; the budget is the owner's constant in
    `scripts/cpu-shape-check.sh` (`G8_BUDGET`, 11.50 ms after the answer-rule landing) — never
    quote an older number.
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
