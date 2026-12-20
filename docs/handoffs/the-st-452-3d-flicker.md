# #452 — the braindamage 3D part — handoff for the second sitting: the machine runs the timer-B frame job ~27 % too slow per field

> **Brief for the next session (second sitting), written 2026-12-20 on `origin/main` `2c983f76`.**
> Ticket **#452**, parent sitting **#412**. The first sitting's landing: PR #454, merge **`1ba6379c`** — docs only,
> `docs/handoffs/the-st-452-after-3d-flicker.md` (the record of sitting 1) plus the brief this file replaces.
> **Status: `#452` is OPEN; no source change exists for it yet.** The branch `452-3d-flicker` exists in
> `/opt/data/the-st-wt/452-3d-flicker` — do **not** create a worktree; `git fetch -q origin && git merge --ff-only origin/main`
> first. Evidence outside scratch: **`/opt/data/cache/stuck2-452/`** (see §7).

## 0. State of play in three lines

1. **The blank screen is explained**: an address error at `$22970` in the demo's 3D display-list loop (`$2295A`),
   re-entered at `$2299C` by a `$7FFE rts` of the shared bytecode interpreter with stale loop globals
   (`$D0=0`, `$229A8=$2206C`), caught by the loader's catch-all vectors → `$302 STOP` → `$306` blank palette →
   `$31A BRA.S *`. Deterministic in the-st at frame **9456 / 82 937 682 instructions**
   (`boot --floppy A --insert-at 2300:B`).
2. **The oracle passes**: vendored Hatari 2.6.1 (realtime, STE 1 MB, EmuTOS-UK, same two store `.msa`s, B swapped
   into drive A when guest `$F01FE == $C60A`) runs past the 143.3 s crash instant and shows later parts — the demo
   does not halt on silicon. The flicker fields are already in the machine's committed tube fields (field 8618:
   cube outlines only, no fills; 51 fields in 8300..9310 repeat the digest of the field 4 earlier).
3. **Sitting 2 found the divergence**: with RAM snapshots at the same guest instruction on both machines, the-st
   and Hatari are **identical through heavy hit 5** (only the STE DMA-sound player state differs from the start)
   and **differ by hit 9**; the instruction streams are identical for **854 instructions** from hit 5, then at
   `$21722` the-st takes the **VBL interrupt** where Hatari does not. Per field Hatari executes ~**10 800**
   instructions (≈4 600 of them the idle spin at `$213D0`) while the-st executes only ~**6 000** (≈290 spins):
   the-st's timer-B handler (`$21634` → `rte`) costs **≈140 000 cycles** of the 160 256-cycle field versus
   Hatari's ≈114 000. Inside it, ordinary memory-accessing instructions in the-st trace cost ~1.5–2× the MC68000
   nominal (§4), while the single-step core still matches the mame corpus exact-clock 100 %. **The next session's
   job is to find where those extra clocks come from in the machine path (not the core's single-step) and fix them.**

## 1. Setup and reproduction (copy-paste)

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-452; mkdir -p "$TMPDIR"
cd /opt/data/the-st-wt/452-3d-flicker && git fetch -q origin && git merge --ff-only origin/main
# symlinks/roms only if the worktree lacks them (a fresh worktree would need them):
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/ 2>/dev/null || true
dotnet build TheST.sln -c Debug -v q -nologo; dotnet build TheST.sln -c Release -v q -nologo
H=./tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-picture  | tail -1   # picture PASS — the painted picture is the screen
$H check-view     | tail -1   # view PASS
$H check-frame-rgba | tail -1 # frame-rgba PASS
$H check-host-loop | tail -1  # host-loop PASS
```

The disks (MSA, 82 tracks × 2 sides × 10 sectors): A = `/opt/data/the-st/store/9079582d5988370c.msa`,
B = `/opt/data/the-st/store/e5afa1ae565c150c.msa`. (The `braindamage_*.st` files in
`/opt/data/cache/stuck2-440/` are single-sided half-disks — never boot those; correct 839 680-byte decodes of
both sides are `/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st`.)

The scratch probe used for every reading in this file lives at `/opt/data/cache/stuck2-452/probe/` (source
`Program.cs` + `stprobe.csproj`, referencing `src/TheST.Emulator/TheST.Emulator.csproj`; build in a scratch copy so
the worktree stays clean):

```sh
mkdir -p /opt/data/cache/scratch-452/probe && cp /opt/data/cache/stuck2-452/probe/{Program.cs,stprobe.csproj} /opt/data/cache/scratch-452/probe/
cd /opt/data/cache/scratch-452/probe && dotnet build -c Release -v q -nologo
S=/opt/data/cache/scratch-452/probe/bin/Release/net11.0/stprobe
$S --floppy /opt/data/the-st/store/9079582d5988370c.msa \
   --insert-at 2300:/opt/data/the-st/store/e5afa1ae565c150c.msa --frames 9460 --frames-csv --out /tmp/p452
```

That replay stops at `pc=00031e` (frame 9456 boundary = 82 937 682 instructions; the parked `BRA.S *` is at `$31A`,
`M68000.PC`/`_au` reads `$31E`). The harness equivalent:
`tools/validation-harness/bin/Release/net11.0/validation-harness boot --floppy <A.msa> --insert-at 2300:<B.msa> --frames 20000 --keep-frames --probe-every 250 --out <dir>`.
B must be in the drive when the loader's poll checks the word at `$F01FE` (`cmpi.w #$DF39,$F01FE`); with A still
in, the loader spins at `$07FD54` forever. Any insertion between A's load and the poll (≈ frame 2250+) works;
`2300` is what all numbers here use. The owner's live sitting (161 108 754 instructions, frame 24 660) is the same
demo-relative field, 7 156 fields after B went in.

## 2. The demo's 3D-part machinery (what the trace shows)

Addresses below are from the replay's RAM at frame 9455 unless noted (`$D0`/`$229A8`/`$2168E` … are the demo's
own globals in low RAM; it took the vector table area as workspace).

- **Frame clock**: 1 line = 512 CPU clocks = 2 048 model ticks; 1 field = 313 lines = 641 024 ticks = 160 256 clocks;
  1 CPU clock = 4 ticks. Harness "frames" are tick slabs of 641 024, offset from the raster field; `stprobe` frame
  boundaries are not raster line 0.
- **MFP timer B is in event-count mode on DE edges** — `TBCR` (`$FFFA1B`) written `$08` (event count on DE edges;
  AER bit 3 selects the edge), `TBDR` (`$FFFA21`): `$19` (25) armed by the VBL continuation `$215E2`, then `$02` by
  `$21606`. Measured per field: `DeRecords` +400 (200 lines × 2 edges), `Timers.DeCounts` +200,
  `Timers.TimerBExpiries` +75.
- **Interrupt map**: VBL = vector `$70` → `$0C3062` (STE DMA-sound player; it tail-jumps through vector `$74` →
  `$215E2`, which sets `usp=$21760`, arms timer B and `rte`s). Timer B = vector `$120` → `$21606` then `$2161E`
  (light: writes 4 palette words from `(usp)` to `$FF8240/$FF8244`, advances `usp` 8 bytes; when the word at `(a0)`
  is negative → heavy path `$21634`). The heavy path sets `sr=#$2300` at `$21636`, so VBL and further timer-B light
  interrupts fire *inside* it.
- **Heavy path = the "frame job"** (`$21634` → … → `$21684 bsr $22930` → `$21688 movem restore` → `rte`). One per
  field, entered at raster line ≈236–240, cycle ≈98–110 (`LineGeometryAt` — two probe runs reported 236 and 240
  for the same clock; verify the offset if you use line numbers). Job pieces, in order: `$21650` (`movem`),
  `$216D6` (sets blitter regs and runs the `$21718` sprite-blit loop: 75 iterations of `dbf d7,$21718`, two small
  HOG blits each, `XCOUNT=10`, `YCOUNT=2`, `HOP=2`, `LOP=3`), `$214D8`, `$220EA` (3D matrix/vertex arithmetic),
  `$216AC` (advances the work-buffer pointer `$2168E` down a long table at `$247AE`: entries `base` → `$21698 =
  base`, `$2168E = base + 12`; stride `$177C` = 6 012, i.e. a 12-byte header + 6 000-byte buffer per field),
  `$21A1E`, then `$22930`.
- **`$22930` = the display-list loop** (`$2295A`..`$229A6`):
  1. starts a **HOG blitter clear** of 3 000 words at `$2168E` (`$8A32=$2168E`, `$8A2E=2`, `$8A36=$0BB8`,
     `$8A38=1`, `$8A3B=0` LOP=0, `$8A3A=1` HOP=1, `$8A3C=$C0` BUSY+HOG) → the CPU stalls to the end of the clear
     (measured: 48 080 ticks = 12 020 clocks = 3 000 words × 4 clocks ✓ one write access per word, no reads);
  2. `$2202E` holds the **count word** (6), read into the low-RAM word `$D0` at `$2295E`; records of 5 words at
     `$22030` (4 vertex byte-indices into the vertex table `$2206C` + a dispatch offset `d4`);
  3. per record: `tst.w d4; bmi` skips culled faces (4 of 6 have `d4=-1`), else `jsr $22998(pc,d4.w)` →
     `$229DC` (`d4=$30`) or `$229EC` (`d4=$40`, adds 2 to `a1`) → the rasterizer stub `$22A32` (bytecode run by the
     shared interpreter; vertex table `$2206C`, sine table `$24E56`);
  4. `$22992` stores the next-record pointer in `$229A8`; `$2299C` reloads `a0` from it; `$229A0 subq.w #1,$D0;
     bne $22962`; `$229A6 rts`. The loop uses **globals** (`$D0`, `$229A8`) and is not re-entrant. All `$22930`
     calls in frames 4000..9460 (80 of them) come from `$21684`; the loop only runs from field ≈9376 to 9455.
- **The main thread** is a bytecode program run by the same interpreter (`$1Bxx`/`$25xx`/`$22Axx`/`$22CB6`/`$7FFE`
  `rts`); when its work is done it spins at `$213D0 bra.s *`. The interpreter **uses the CPU stack** itself (16-bit
  data and 32-bit return addresses interleaved; stack area `$FEA00`–`$FFFxx`; the 68000 interrupt frame is 6 bytes
  so SP is 2-mod-4 during handlers). Main and the timer-B frame job share interpreter, stack and the display-list
  globals — the demo's re-entrancy hazard.
- **Sitting-1 crash chain (frame 9455→9456)**: heavy path line ~236 of 9455 → DL runs its 2 visible faces → `rte`
  at clock 6060922456 (field 9456) → main resumes mid-VM at `$1bd8` → a `$7FFE rts` pops **`$2299C`** (the DL loop's
  post-`jsr` address) with `$D0=0`, `$229A8=$2206C` (left by the handler's DL) → `$229A0` subq → `$FFFF` → loop
  re-enters at `$22962` and reads the vertex table `$2206C` as a 7th record → `$22970 move.l 0(a1,d0.w),d0`
  with `d0=$FFE1` → odd EA **`$2204D`** → address error (vector 3 = `$302` catch-all) → `STOP #$2300` → wake falls
  into `$306` (clears palette with entry 0, `sr=#$2700`, `BRA.S *` at `$31A`). Fault address `$0002204D` sits at
  `$FEA92` in `ram-9456.bin`. Evidence: `trace/trace-9452-9456.txt`, `sit2/ram-9455.bin`, `sit2/ram-9456.bin`.
- **Flicker witness (sitting 1)**: per-field digest CSV over frames 8300..9310 shows 51 fields repeating the digest
  of the field 4 earlier (gaps mostly 9–12). Pictures `pics/g8615..g8622.png`: 8616 filled cube → **8618 outlines
  only, no fills** → 8620/8621 repeat 8616/8617 → 8622 resumes. The bad field is already committed by the machine;
  the host/page path is not needed to explain it.

## 3. Sitting 2 — the differential method (reusable; this is the heart of this handoff)

**Idea.** Both emulators are deterministic. Dump the same 1 MiB of guest RAM at the same *guest instruction*
(the timer-B heavy-path entry `$21634`, once per field = a natural per-field anchor), diff the dumps, bisect the
first field where they differ, then diff the *instruction streams* across that bracket to the first differing PC.

**stprobe additions (in `/opt/data/cache/stuck2-452/probe/Program.cs`)**:
- `--call-lo 21634 --call-hi 21634 --call-max N --call-from 0`: ring/log hits of `$21634`; the call log prints
  `line/cyc/lineTicks/tbe/dec/der` (`SystemControlUnit.LineGeometryAt`, `Timers.TimerBExpiries`, `Timers.DeCounts`,
  `SystemControlUnit.DeRecords`).
- `--ram-hit a,b,c`: dump `ram-hit-<hit>.bin` (1 MiB) at those hit numbers.
- `--call-from F`: installs the observers lazily at frame boundary F (the boot then runs at Release speed; it also
  **restarts the hit numbering at 0**, see the pitfalls).
- `--trace F0:F1`: per-instruction trace `frame clock pc op` (use `--call-from` ≤ F0 so it is cheap).
- `--picture-at F,…` (PPM of the committed tube picture), `--ram-at F,…`, `--frames-csv` (per-field digest/diff),
  `--peek F:ADDR:LEN`, `--write-watch/--read-watch` + `--watch-from/--watch-to` (Debug builds only, cycles.txt; Debug
  is ~6× slower — a Debug replay to frame 9 385 takes ~9.5 min, do not use it for a full replay).
- Build note: `dotnet build -c Release` on this project is real but takes ~0.3 s (project reference to
  TheST.Emulator); check `strings -el bin/Release/net11.0/stprobe.dll | grep -- --ram-hit` if in doubt.

**Hatari as oracle (vendored 2.6.1-devel; drivers `/opt/data/cache/stuck2-452/probe/orch*.py`)**:
- Binary `/opt/data/cache/hatari-build/src/hatari`; `LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib`;
  `SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy`; isolated `HOME`.
- Args: `--machine ste --memsize 1 --cpuclock 8 --sound off --vsync off --statusbar off --confirm-quit off
  --tos /opt/data/the-st/roms/emutos-1.4/etos256uk.img --patch-tos off --disk-a <A.msa> --control-socket <unix socket>
  --log-level info`. **Realtime only** (`--fast-forward on` loops the AMEN starfield); swap the disk with
  `hatari-option --disk-a <B.msa>` when the poll word at `0x000f01fe` reads `c60a` (poll via
  `hatari-debug m w 0x000f01fe-0x000f0202`).
- Control socket: Hatari is the **client**; the driver binds/listens on an `AF_UNIX` socket and `accept()`s.
  Every command line must be prefixed (`hatari-debug …`, `hatari-option …`) — a bare `b …` is rejected
  (`missing arg or unrecognized command: 'b'`). Numbers need `0x`/`$` prefixes. Not `--cmd-fifo` (EAGAIN spam).
- Per-field anchor & dumps: `hatari-debug b pc = $21634 :N :trace :once :file cmds.txt` — skip count `N` must be
  ≥ 2 ("break only on every N hit": `:2` fires at hits 2,4,6…, `:80` at 80; **`:1` is rejected** — omit the number
  to hit the first match), `:trace` means "print, don't drop to the debugger", `:once` deletes the breakpoint
  after its hit, `:file` runs debugger commands on each hit. Several breakpoints can be armed at once for a
  bisect ladder (`:3 :5 :9 :17 :33 :65` in one run). `cmds.txt` holds e.g. `savebin /path/hatari-hN.bin $0 $100000`.
  Hit numbers count from breakpoint installation (armed before boot, so hit 1 = the demo's first `$21634`) and
  **agree with stprobe's global hit numbering** (RAM identical at hit 1 apart from sound).
- Instruction trace for the PC-stream diff: at hit 5 a breakpoint file runs `trace cpu_disasm`; at hit 9 another
  runs `trace none` + `savebin`. Output goes to Hatari's stdout/log as lines `00021634 4238 fa1b  clr.b $fffffa1b.w`
  (8-digit PC, opcode, disasm; ignore the ~1 070 symbol-loading lines `_bootflags`, `xbios.o`, … when parsing).
- Screenshots: `.bmp` only in this build (no libpng; `.png` refused). `hatari-debug screenshot <path.bmp>`.

**The result of the bisect (identical VM, same field numbering)**:

| heavy hit | field | the-st vs Hatari RAM diff |
|---|---|---|
| 1 (clock 6009653176) | 9376 | 233 bytes: DMA-sound state only (`$C30EB..$C30F3`, `$E097A..$E0A49`) + stack top `$FFF5C..$FFFB1` (~22 B) |
| 2 | 9377 | 232 bytes, same classes |
| 3, 5 | 9378, 9380 | 232 / 227 bytes, same classes — **graphics region `$25000..$AA000` = 0 bytes** |
| 9 | 9384 | +52 **graphics** bytes: Hatari drew a diagonal edge (`04 02 01 80 40 …`, stride 40) into the 6 000-byte work buffer at `$33672` (buffer #6 of the `$247AE` ring); the-st has zeros there |
| 17 | 9392 | 999 graphics bytes |
| 33 | 9408 | 10 418 graphics bytes |
| 65 | 9440 | 53 952 graphics bytes |
| 80 | 9455 | 78 647 total bytes in 14 170 ranges (work buffers `$34000..$98000`, screen/stack `$FE000..$FFFFF`) |

The only non-graphics diff present from hit 1 is the **STE DMA-sound player** state (`$C30F0` = current sound-DMA
pointer `$000E097A` in the-st vs `$000DBAE2` in Hatari; the ~205-byte tilted sample at `$E097A` in the-st sits at
`$E0A74` in Hatari) — a separate, older divergence; do not let it hide the graphics one, but note it if the fix
touches sound DMA. (The `$FFFxx` stack-top diffs are residual saved registers of the sound/VBL handler; they grow
with the drift below.)

**Instruction-stream diff, hit 5 → hit 9** (`sit2/st-trace-9380-9386.txt` vs `sit2/hatari-trace-hit5-hit9.log`,
sliced from the `> trace cpu_disasm` line to the `> trace none` line):
- PC sequences identical for **854 instructions** (from `$21634` of hit 5: the job through the first sprite blits),
  then **diverge at `$21722`** (`lea (6,a0,d6.w),a0` in the `$21718` loop):
  - Hatari: `$21722 → $21726 move.l a0,$8A24 → …` continues the loop;
  - the-st: `$21722 → $0C3062` (the VBL handler: `$C3062 → $215E2 → …`) → then back to `$21726`.
- So the first difference is *where the VBL interrupt lands*, not the code itself. Field statistics explain it:

| per field (one VBL to the next, `$0C3062` to `$0C3062`) | Hatari | the-st |
|---|---|---|
| instructions executed | 10 347–11 270 | 6 004–6 164 |
| `$21718` loop iterations | 75 | 75 |
| heavy job / DL / `jsr $22998` counts | 1 / 1 / 1–2 | 1 / 1 / 1–2 |
| idle spin `$213D0 bra.s *` iterations | ≈4 600 | ≈290 |
| idle spin time | ≈46 000 clocks | ≈4 600 clocks (spin gap 64 ticks = 16 clocks/iteration in the-st trace) |

Structure is identical; the **time budget is not**: the-st's heavy path (`$21634`→`rte`) costs **140 252 clocks** of
the 160 256-clock field (leaving main ~20 000 clocks per field total, of which the spin is ~4 600); Hatari's leaves
≈46 000 clocks of idle spin, i.e. its heavy path is **≈114 000 clocks**.

**the-st handler phase durations (ticks→clocks; 4 ticks/clock, from the trace)**:

| phase | clocks |
|---|---|
| `$21634`→`$21650` | 140 |
| `$21650`→`$216D6` | 288 |
| `$216D6`→first `$21718` | 336 |
| `$21718` loop, 75 iterations × 780 | 59 588 |
| `$214D8`→`$220EA` | 384 |
| `$220EA`→`$216AC` (3D arithmetic routine) | 6 132 |
| `$216AC`→`$21A1E` | 280 |
| `$21A1E`→`$21684` | 3 624 |
| `$21684`→`$22930` | 32 |
| **DL `$22930`→`$229A6`** | **69 152** |
| `$229A6`→`rte` tail | ≈1 300 |

Inside the DL the HOG clear stall is 48 080 ticks = **12 020 clocks** (3 000 words × 4 clocks: matches the model's
`AccessTicks = ClocksPerAccess(4) × 4 ticks = 16 ticks = 4 clocks` per access with LOP=0 → 1 access/word) and each
20-word sprite blit stalls ~688–720 ticks (**172–180 clocks** = 20 words × 8 clocks for LOP=3 source-read+dest-write
+ start latency), i.e. the blit costs themselves look nominal.

**The anomaly (where to dig):** the *instruction gaps* in the the-st trace are ~1.5–2× the MC68000 nominal for
ordinary bus-accessing instructions — e.g. `move.l a0,-(sp)` 24 clocks (nominal 12), `move.l (a0)+,$FF8240`/`$8244`
48 (24), `tst.w (a0)` 16 (8), `move.l usp,a0` 8 (4), `move.l a0,$FF8A24` 32 (16), `move.w #$0002,$FF8A38` 32 (12),
`move.b #$C0,$FF8A3C` 32 (16), `movea.l (sp)+,a0` 24 (12), `rte` 40 (20), `bra.s *` 16 (10), `movea.l (a2)+,a0`
24 (8) — while the single-step core is exact: `validation-harness cpu-tests --corpus mame --file MOVE.l` prints
`bus cycles 22 319, internal clocks 22 714, corpus length 111 990, exact-clock tests 2 500 (4 bus + internal ==
length: 100.0 %)` (and `--file Bcc` 5 000 tests 100 %). All measured gaps are multiples of 16 ticks (4 clocks).
Caveat before you trust the factor: the trace's clock is `Chip.Clock` at the instruction-entry
`Emulator.Observer?.Invoke(Clock, opcode, _at)` (`M68000.cs:1572`); if the Engine's wake instants are exact it is
the true start time, and the sums do equal the field exactly (VBL→VBL = 641 024 ticks). Cross-check a single
instruction's cost with `Debug` `ClockObserver` (`M68000.Clock.cs`) or a tiny `SingleStepBus` vs machine comparison
before concluding the core is at fault — the corpus proves the *single-step* path right, so the extra clocks live
in the machine path (bus/arbitration/wake scheduling), not in the decode.

## 4. What the next session has to do (ordered, with acceptance)

1. **Locate the extra clocks per instruction in the machine path.**
   - Read `src/TheST.Machine/Cpu/M68000.Bus.cs` (where reads/writes call `WaitUntil`/`ClocksAsync` and the
     arbitration handshake), `M68000.Arbitration.cs`, `Engine.cs` wake scheduling (`ExecuteDate`/`Resume` set
     `chip.Clock = t`), `Chip.cs` `WaitUntilAwaiter`, and how a plain `ReadWordAsync` spends its 4 clocks
     (nominal bus cycle) plus whether a second wait/rounding is added per access or per boundary.
   - Instrument without touching tracked files if you can: a Debug `ClockObserver`/`CycleObserver` run over a
     3-instruction sequence, or compare a machine trace's gaps for an instruction the corpus pins (e.g. `move.l
     (a0)+,(a3)+` 20 clocks) against its observed gap. The corpus single-step is the control: if the same
     instruction is 20 clocks there and 40 in the machine, the difference is the machine's bus path.
   - Shape of the excess: `move.l a0,$FF8A24` (16) shows 32; `move.l a0,-(sp)` (12) shows 24; `bra.s *` (10) shows
     16; `move.l (a0)+,$FF8240` (24) shows 48 — roughly one extra pass of the instruction's bus cycles or an extra
     4-clock wait per bus cycle. Check whether the bus path charges the nominal clocks *and* a second `WaitUntil`
     for the same access, or whether a trailing prefetch after `ClocksAsync` is charged 4 clocks per word on top.
2. **Re-target against Hatari's budget**: after the fix a per-field VBL-to-VBL segment of the `stprobe --trace`
   should show ~10 000–11 000 instructions and ~4 500–4 700 idle `$213D0` spins (mirroring Hatari), the handler
   ≈114 000 clocks, and the VBL to land on the same instruction as Hatari at hit 5's field (PC streams identical
   through `$21722` and beyond).
3. **Witness both symptoms** on the replay (the brief's original bar):
   - crash gone: the replay to `--frames 12000` never shows `pc=$00031e`; the frames after 9455 show the later
     parts (Hatari's oracle: "UTOPOS NOW!", the fire fractal);
   - flicker gone: the per-field digest CSV for the 3D part (frames ≈8400–9300) has no field equal to the digest
     4 fields earlier (or at least the `g8618`-class wireframe fields and their ~10-frame cadence are gone), and
     the committed pictures show fills where they did before;
   - the differential check: at heavy hits 5 and 9 the-st and Hatari RAM agree in the graphics regions (the
     sound-DMA state will still differ — either fix that too or explicitly keep it out of the ticket).
4. **Grade and land.** Machine-side fix: add/read a row in the right check (`check-clocks` G4 for clock
   arithmetic, `check-bus`/`check-arbitration` for the bus path, `check-blitter` if a blit cost moves; a replay/state
   row for the demo if the toolchain has one), run `scripts/cpu-shape-check.sh` (corpus 317 500 both columns,
   folds, G8) and `scripts/validate.sh`; if folds or the `check-scu-trace`/`check-mfp-trace` goldens move, quote
   both trees' boots and ask the owner's bless in the same turn the PR opens (`the-st-handoffs` skill; #440's
   precedent). Commit the fix + row only; the scratch probe and its flags stay outside the tree.

## 5. Tooling reference (exact recipes from sitting 2)

Everything the next sitting needs is in `/opt/data/cache/stuck2-452/probe/` (copied from scratch after use):
`Program.cs` (stprobe, current flags), `stprobe.csproj`, `lin-Program.cs` (one-file linear disassembler used as
`lin <ram.bin> 0 <startHex> <endHex>`; build it against `src/TheST.Emulator/TheST.Emulator.csproj`, Debug, with
`DOTNET_ROOT=/opt/data/.dotnet` on PATH), `hatari_oracle.py` (first oracle driver: realtime, swap at
`$F01FE==c60a`, `r` + `.bmp` screenshots), `orch5.py…orch10.py` (differential drivers: `orch5/6/7` single-hit dumps,
`orch8` ladder `:3 :5 :9 :17 :33 :65`, `orch10` trace start/stop at hits 5/9; all share the same start/swap loop).

Useful one-liners (Python, as used):

```python
# count hits / find first PC divergence (st trace is "frame clock pc op")
st=[l.split() for l in open('st-trace-9380-9386.txt')]
spc=[r[2] for r in st if len(r)==4]
i0=[i for i,r in enumerate(st) if r[2]=='021634' and r[1]=='6012217224'][0]   # hit 5 entry clock
# Hatari trace lines from the log between '> trace cpu_disasm' and '> trace none'
import re
hp=[m.group(1) for l in loglines if (m:=re.match(r'^0*([0-9a-f]{6}) ',l))]
first=next(i for i in range(min(len(hp),len(spc)-i0)) if hp[i].lower()!=spc[i0+i].lower())
```

Dump-diff by class (used for the bisect table): sound = `$C3000..$C3100` and `$E0000..$E6000`; graphics =
`$25000..$AA000`; stack = `>= $FF500`; anything else separately. (The first diff at hit 9 sits at `$3416c`:
decode one 32 000-byte block from `$34000 + 32 000·k` as a 320×200 4-plane screen — line = 160 bytes, 4 planes
word-interleaved — to see the cube tiles and the `blk5_st/hat/diff` pictures.)

Memory-map notes for diff reading: the 6 000-byte work-buffer ring is `$247AE` (longs; `base = table[i]`,
buffer = `base+12`, stride `$177C`); `$21698` = current base, `$2168E` = current base+12 (blitter dest);
`$21692` = 6×hit, `$21696` = 4×hit (word counters); display-list count at `$D0` (from `$2202E`), next-record at
`$229A8`, records at `$22030` (5 words each: d0..d3 indices, d4 dispatch), vertex table `$2206C`;
vertex/record data is per-field (differs between field 9455 heavy entry and its boundary dump — compare like with
like); screen pages are elsewhere in `$FE000..$FFFFF` (diffs there include stack). The `$E097A` sample buffer and
`$C30F0`/`$C30E8..` are the DMA-sound player state.

Pitfalls (all real, hit in sitting 2):
1. `stprobe --call-from F` restarts the hit numbering at 0 for the hits after F — compare dumps only from runs
   with the same `--call-from` (or none: global numbering from boot).
2. Hatari breakpoint skip `:1` is invalid; omit the count for the first hit. `:N` fires at hits N, 2N, …
   (with `:once` at the first of those).
3. Hatari control-socket command lines need the `hatari-debug`/`hatari-option` prefix; raw `b …` fails.
4. Hatari trace output includes ~1 070 non-instruction lines (symbol loading); filter with `^0*[0-9a-f]{6} `.
5. `--fast-forward on` never advances braindamage past its first starfield; realtime run to hit 5 = ~185 s wall
   (43 s to swap + ~141.5 s to the first heavy field + 1.6 s for 80 hits).
6. `.bmp` screenshots only; **do not** run a 9 400-frame replay with the Debug probe (≈9.5 min; Release ≈95 s).
7. The owner's frame 24 660 / 161 108 754 instructions is the same demo-relative field as the replay's 9456
   (7 156 fields after his B insertion); don't anchor on absolute frame numbers.
8. `M68000.PC` reads `$00031E` in the parked `BRA.S *` at `$31A` (prefetch) — the spin is at `$31A`.
9. `stprobe`'s `--picture-at` needs a snapshot; the probe now computes one for those frames.
10. The two probe runs disagreed on `LineGeometryAt` line (236 vs 240) for the same clock — treat line numbers as
    ±4 unless you re-derive the offset from the same run.
11. The `braindamage_*.st` in `/opt/data/cache/stuck2-440/` are single-sided half-disks; boot the store `.msa`s
    directly or the `*_ds.st` decodes.
12. The 3D part's `$22930` writes blitter registers and starts a HOG blit; read `design/blitter.md` §2–§4 for the
    register map before guessing what the blit paints.

## 6. Reading list

- `docs/handoffs/the-st-452-after-3d-flicker.md` — sitting-1 record (crash table, oracle timeline, flicker sequence).
- `docs/handoffs/the-st-440-after-halt-spurious.md` — the `TimersAndEvents` reset/IRQ law and bless rules.
- `the-st-handoffs`, `the-st-68000-core`, `the-st-analysis-toolchain`, `the-st-host-layer`,
  `the-st-perf-measurement` skills; `the-st-handoffs/references/reference-emulator-oracle.md` (Hatari recipe).
- `design/beam-raster.md` (§2 DE, §4 raster tables), `design/crossings.md`, `design/timers-and-events.md`,
  `design/blitter.md` (§2–§4 the blit loop and clocks), `design/cpu-core.md` (§5, clock laws), `design/validation.md`
  (G4/G8), `src/TheST.Machine/Cpu/M68000.Bus.cs`, `M68000.Arbitration.cs`, `M68000.Clock.cs`, `Engine.cs`.
- Issues **#452** (owner's report) and **#412**'s last comments.

## 7. Evidence map (`/opt/data/cache/stuck2-452/`)

- `braindamage_{a,b}_ds.st` — correct double-sided decodes (839 680 B).
- `sit2/ram-9455.bin`, `ram-9456.bin` — the-st at the crash boundary and after the address error (fault `$2204D` at
  `$FEA92`); `sit2/bisect/ram-hit-{3,5,9,17,33,65}.bin` — the-st dumps at heavy hits (global numbering);
  `sit2/bisect/hatari-h{3,5,9,17,33,65}.bin`, `hatari-hit1.bin`, `hatari-h9-stop.bin` — Hatari dumps at the same
  hits; `sit2/st-hit80.bin`, `sit2/hatari/hatari-hit80.bin` — hit 80 (field 9455) pair; `sit2/bisect/st-hit1.bin`
  / `hatari-hit1.bin` — hit 1 pair.
- `sit2/st-trace-9380-9386.txt` (the-st instruction trace, frames 9380–9386 = global hits 5–10),
  `sit2/hatari-trace-hit5-hit9.log` (Hatari log with `cpu_disasm` between hits 5 and 9),
  `sit2/heavy-path-line-geometry.txt`, `sit2/dl-calls-from-4000.txt`, `sit2/st-trace-calls.txt`.
- `trace/trace-9452-9456.txt` (sitting 1 crash trace), `trace/call-lo-300-hi-31c.txt`,
  `trace/frames-csv-9456.csv` (per-field digests), `pics/g8615..g8622.png` (flicker), `pics/pic*.png`
  (the-st 3D part), `pics/rv*.png` + `hatari_oracle_timeline.txt` (oracle).
- `probe/` — `Program.cs`, `stprobe.csproj`, `lin-Program.cs`, `hatari_oracle.py`, `orch*.py`.
