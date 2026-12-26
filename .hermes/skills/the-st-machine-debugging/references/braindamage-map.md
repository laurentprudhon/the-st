# The braindamage map — the demo, the crash chain, the machine laws

The demo map the #434/#440/#452/#467 sessions derived, kept in the repository so the next
machine-behaviour bug starts from here rather than from scratch.

## The demo

- **Disks**: A `9079582d5988370c.msa`, B `e5afa1ae565c150c.msa` under `/opt/data/the-st/store/`;
  double-sided `.st` decodes at `/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st` (839 680 B,
  82 tracks × 2 sides × 10 sectors). B is inserted at frame 2300; the loader polls `$F01FE ==
  $C60A`; the demo's own boot code at low-RAM `$300` matches A's boot track at offset `$200`.
- **Post-#452 timeline**: 3D part starts around frame 7729 (was 9376 on the slow bus); the old crash
  happened at frame 9456 / 82 937 682 instructions (`pc=$00031e`); after the fix a 12 000-frame
  replay passes 159 313 097 instructions (`pc=$0ffc40`) and reaches "ORDER UTOPOS® NOW!" (frame
  9808) and the fire fractal (frame 10557).
- **Frames**: 1 line = 512 CPU clocks = 2 048 ticks; 1 field = 313 lines = 641 024 ticks = 160 256
  clocks; 1 CPU clock = 4 ticks. Harness "frames" are tick slabs of 641 024 offset from the raster
  field; probe frame boundaries are not raster line 0. `LineGeometryAt` line numbers can disagree
  by ±4 between runs for the same clock.
- **Timer B**: MFP timer B is in **event-count mode on DE edges**: `TBCR` ($FFFA1B) = `$08` (event
  count on DE edges, AER bit 3 selects the edge); `TBDR` ($FFFA21) `$19` (25) armed by the VBL
  continuation `$215E2`, then `$02` by `$21606`. Per field: `DeRecords` +400 (200 lines × 2 edges),
  `Timers.DeCounts` +200, `Timers.TimerBExpiries` +75.
- **Interrupt vectors**: VBL = vector `$70` → `$0C3062` (STE DMA-sound player; tail-jumps via
  vector `$74` → `$215E2`, which sets `usp=$21760`, arms timer B and `rte`s — in the 3D part; the
  vector is the demo's section hook and is re-pointed per section: in the post-3D sections it is
  `$0053BA`, the DMA-sound/palette/counter-walk handler). Timer B = vector
  `$120` → `$21606` then `$2161E` (light: writes 4 palette words from `(usp)` to `$FF8240/$FF8244`,
  advances `usp` 8; when the word at `(a0)` is negative → heavy path `$21634`). The heavy path sets
  `sr=#$2300` at `$21636`, so VBL and further timer-B light interrupts fire *inside* it.
- **Heavy path ("frame job")**: `$21634` → `$21684 bsr $22930` → `$21688 movem` → `rte`, entered
  at raster line ≈236–240, cycle ≈98–110. Post-#452: 83 276 clocks; loop iteration 568 clocks; VBL
  at +36 904 clocks and 1 181 instructions into it (Hatari 1 236). Post-#467: loop iteration
  2 248 ticks (562 clocks), the VBL 1 189 instructions into the job (Hatari 1 236), per-field
  instructions 11 858–12 449 (was 10 508–10 546). Job pieces: `$21650 movem`,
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
- **Work-buffer ring**: table `$247AE` longs; `base = table[i]`, buffer = `base+12`, stride `$177C`
  (6 012 = 12-byte header + 6 000-byte buffer); `$21698` = current base, `$2168E` = current base+12
  (blitter dest); `$21692` = 6×hit, `$21696` = 4×hit (word counters).
- **Sound DMA**: `$C30F0` current sound-DMA pointer, `$E097A` (the-st) / `$E0A74` (Hatari) tilted
  sample buffer; the state differed from hit 1 before #452 and agreed after the bus fix.

## The machine laws the chain landed

- **#434**: a wait must subscribe to RDY/BG only while a burst FIFO is published; `HasRecordAfter`
  ignores `Instant` and `IsCompleted` ORs all subscribed wires. A synchronous spin keeps
  `Engine.Run` inside `DrainInstant → Execute* → continuation.MoveNext()`; `MachineTime` freezes
  and the SCU's own `guard > 2000` only covers `while (due <= Clock)`, not the outer loop.
- **#440**: MFP `/RESET` must drop the SCU's MFP interrupt line (don't clear `_irqAsserted` ahead
  of `UpdateIrq`); a faulted interrupt acknowledge becomes vector 24 spurious without reading as a
  double fault; a halted 68000 must wait on `Wires.Reset` so `/RESET` can revive it.
- **#452 → #467**: the answer is the earliest instant on the CPU clock's own 4-tick grid at or
  after `assertion + 16 ticks` (one full bus cycle): a phase-0 or a phase-8 assertion is answered
  in 4 clocks (`AckStrobe` in `SystemControlUnit.Phases.cs`; phase 0 is a legal `ICLK8B` edge too —
  the flip-flop is clocked on it, not on the external-slot boundary). The shared `MD` wire carries
  the answer's word and the video's four-word group delivery, so every reader takes a cycle's word
  **by sequence** (the `MD` record before the `Answer` record: `M68000.EndCycle`, the harness
  `BusDriver`, the FDC audit's `RawBus`). A granted master's grant and a contended slot still cost
  the slot's 250 ns. `design/system-control-unit.md` §3/§5, `design/cpu-core.md` §5, ADR 0011's
  dated correction, `docs/handoffs/the-st-467-after-md-wire.md`.

The traps that recur: a starter killer that changes guest speed moves calibrated fixtures rather
than laws (EmuTOS's timeout machine: `check-disk-mediach`'s `DesktopFrame` moved 939→1124 colour
and 929→894 mono on #452); an interrupt taken at a different instruction is timing, not code; the
prefetch PC (`M68000.PC` = `_au`) is not the executing address; `LineGeometryAt` is ±4.

**Anchoring a Hatari VBL screenshot (#492).** Hatari's `$0c3062` hit counter drifts from the
demo frame (it ran ahead around the 8488 transition), so `b pc=$0c3062 :H` + `H + 6216` compares
two different fields. Arm the VBL one-shot from a timer-B hit's `:file`:
`b pc=$253e6 :H :once :file c.txt` with `c.txt` = `b pc=$0c3062 :once :trace :file shot.txt`
(`shot.txt`: `screenshot …`, `e FrameCycles`, `savebin … $0 $100000`). Compare the-st's
`--ram-hit` dump at that VBL and its `picture-F.ppm`; an 18-stack-byte RAM difference is the anchor.
`picture-F.ppm`'s 3-bit cube (`R=((w>>8)&7)*255/7`) clips the STE palette's bit 3: the same colour
reads brighter than Hatari's BMP ((6,6,8) → 218,218,0 vs 102,102,136), not a defect.

**The video-base rule (law #492, settled).** `$FF8201`/`$FF8203`/`$FF820D` are latches the counter
reads only at the `FRAME` pulse — the field's wrap (`research/gstmcu-silicon-implementation.md` §5.3,
§5.5 step 4: the write nets `WVIDBH*`… have no other reader, "the value written is invisible until
the next frame boundary"). No per-line sampling and no "immediate during the vertical blank": a base
store anywhere in the field, the top border included (the late-3D flip at line ≈5.8), applies at the
next wrap — the flipped bank is displayed one field later while the frame job draws into the other
one (double-buffered, as the demo intends). In the model `EndRasterLine`'s wrap block is that
reload, `BeginRasterLine` samples nothing (`if (!_v) _frameVaBase = VideoBase` is gone), and
`Launch()` opens the field with the same reload so a bench that wrote the latches before the machine
ran gets them. Witness: `check-counters` `TheVideoBaseLatches` (a store at line 5 leaves the field's
counter on the reloaded base; the next wrap reads the latches), `check-counters` 17. Mid-frame
redirection is the writable counter (`$FF8205/07/09`). The ball section 8488–8987 flips at line ≈105
and clears/draws the new buffer in the same field — a live per-line base read tears it.

**The VBL-request law (landed) — the post-3D sections' screen walk.** `VINTB` (level 4) is raised at
the field's wrap, **after** the counter's `FRAME` reload — not at the `VBLANK` window term (line 308
at 50 Hz / 258 at 60 Hz, cycle 502). `VBLANK` still gates the picture: `VerticalBlank()` sets
`_vblank`/blanking only, and `EndRasterLine`'s wrap block sets `_vbl = true; VblRecords++;
RecomputeIpl(instant)` *after* `_frameVaBase = VideoBase & 0xFFFFFE; _fieldVaOffset = 0;
_vaLineStart = _frameVaBase`. A request raised at `VBLANK` arrives five lines before the reload, and
the reload erases any counter store a VBL handler made. On the demo the post-3D handlers (`$0c3062`
tail-jumps through vector `$74` → **`$53BA`** here) write `$FF8205`/`$FF8207` from a 14-byte-record
ring at `$635C` (11 slots, step `$0E`, `$050000…$0A0000`, one screen a field: `move.b (a0)+,$FF8205;
move.b (a0)+,$FF8207; sf.b $FF820F`), so with the request before the reload the field shows the stale
base buffer — the "completely broken" static mosaic (frames ≈14 954–15 734) and the mis-timed credit
cards. With the law: 15 000 / 15 250 / 15 500 show the icosahedron turning, 17 250 "GRAPHICS",
17 500 "Lancelot Owl". The 11 walk banks are `$050080 + k·$8000` (`k = 0..10`, the icosahedron
frames copied from the `$ED4E` template by the section init `$5286`); `$0A8000` is outside the ring.
Hatari asserts its VBL at HBL 0 and calls `Video_RestartVideoCounter()` there (`Video_ClearOnVBL`),
plus the reload at HBL 310 cycle 48 — its comment names the real-ST order ("3 HBL before starting a
new VBL"). Witness: `check-counters` `TheVblRequestAtTheWrap` (17 → 19: level 0 1 000 ticks into the
50 Hz VBLANK, 4 1 000 ticks after the wrap, a store at line 2 after the wrap reads `$050180` at line
65); `check-ipl`'s 60 Hz pair re-based (20 ok); the two wake-chain goldens re-blessed; the fold pair
asked (merged tip: colour `fb4c52e9…`/`10b8e8ff…` desktop 1121, mono `322a4b07…`/`d3f8bf2f…` desktop
**1191** — the mono desktop moves 891→1191 because EmuTOS's empty-drive probe takes its longer
timeout; `validate.sh` L1's 700–1000 window was re-based to 700–1400). A boundary counter read in
this section is the beam's line (`base + 43 × 160 = $2B0E`), not the screen start — the screen is the
base latch. Hatari's `m w 0xff8201-0xff8209` prints words at odd byte addresses (`8201` high, `8203`
mid, `8205/8207/8209` the counter): at the anchor it read base `$031C00`, counter `$0800xx` while the
model read base `$021C00`, counter `$0236xx`. **Steem SSE agrees and adds two residues** (`glue.cpp`
`GetNextVideoEvent`, `run.cpp` `event_start_vbl`/`event_trigger_vbi`, `headers/parameters.h`): the
counter reloads from `vbase` at line 310 (nLines−3) cycle 70 in colour (60 Hz 260/66; mono 500/0) and
again at the trigger, the VBL is pending at line 0 cycle 68 (60 Hz 64; mono 0); its own comment states
the ordering ("Video counter is reloaded 3 lines before the end of the frame (colour); VBLANK is
already on since a couple of scanlines"). Not graded, nothing in the demo writes there: the-st reloads
only at the wrap where both oracles also reload three lines before the field's end (a counter store in
lines 310–312 would still walk here), and the request's sub-line instant (the-st the wrap + interrupt
latency, Steem 68 cycles, Hatari HBL 0).

**The second reload, and which oracle's instant was taken (landed).** The two oracles differ on the
mid-field instant: Steem's cycle numbering is Hatari's (and ours) plus 8 − its `GLU_DE_ON_PAL` is 64
and HSYNC on 472 where Hatari/the-st have 56 and 460 − so Steem's `GLU_RELOADVC_50` 70 is 62 here
against Hatari's `RESTART_VIDEO_COUNTER_CYCLE_STE` 60: **two clocks**, not a different mechanism. The
owner's ruling was to follow Hatari (evidence: "calculated using sttiming.s on a real STF", STF 56 /
STE 60, 60 Hz offset, demo-checked in release notes; Steem's is a bare constant, `GLU_RELOADVC_70 0
//14`, 60 Hz derived with the author's own `//?`). Landed model: `BeginRasterLine` schedules
`_reloadAt = instant + ReloadCycle (60) × 4` on line 310 (50 Hz) / 260 (60 Hz) when not hi-res;
`NextEvent` brings the tick; `RunTests` calls `ReloadVideoCounter()` **before** the tests of that
instant; the wrap calls the same helper (`ReloadVideoCounter` does `_frameVaBase = VideoBase &
0xFFFFFE; _fieldVaOffset = 0; _vaPendingDelta = 0; _vaLineStart = _frameVaBase`). Witness
`check-counters` `TheSecondReload` (19 → 22: line 310 cycle 59 walks `$057D40`, cycle 61 reads the
base `$067840`, hi-res keeps its store through line 500; red on the parent at cycle 61). Cost: one
wake a field with no records → **digests move, streams do not** (colour `fb4c52e9…`→`18f00f48…`,
mono `322a4b07…`→`acac2e84…`; streams `10b8e8ff…`, `d3f8bf2f…` unchanged; desktop/pops unchanged),
`check-scu-trace` wakes 7 134 778 → 7 134 840 (golden re-blessed), `check-mfp-trace` unchanged.

**The wider comparison the owner then asks for** (record `docs/handoffs/the-st-492-after-the-vbl-request.md`
§1c and §1d). §1c — the model vs Hatari's STE table at 50 / 60 / 71 Hz: **agree** on the lengths, the
whole colour horizontal table (PRELOAD 40/36/0, H 56/52/4, H off 376/372/164, BLANK 28/24 and
448/448/184, HSYNC 460/500 and 456/496), V 63/263 and 34/234, VBLANK-on 308/258, the reload,
VBL/ HBL; **differ** — VSYNC asserted at `VBLANK` (308/258 c502) here vs the intermediate HBL
(310/260 c60) in Hatari, VBLANK released at the wrap here vs line 25 / 16 in Hatari, the VSYNC wire
never falling (`BeginRasterLine` clears `_vsync` per line, so the wrap's `if (_vsync) Write(0)`
never runs — a model defect, invisible to the tube), and in mono V 66…466 vs 34…434 (both
unverified), VBLANK 466 vs none, VSYNC 466 vs 501, HSYNC 172/212 vs not modelled. §1d — the latch
instants against the study: base latch + the two FRAME reloads and the twice-decoded mode register
are `documented` in `research/gstmcu-silicon-implementation.md`; the counter's delayed store, the
one-clock FREQ lag (community model), the hscroll rule (ours immediate, Hatari next-line), the
line-width cut-off and the palette tick (ours per pixel, Hatari per scanline) have **no sheet-level
source** — declared readings.

**Anchoring the later sections on the VBL handler — and its drift.** From the 3D part on the demo's
natural per-field point is the VBL handler `$0c3062`: one hit per field in the-st from frame 6 217
(the-st frame = hit + 6 216). Anchor Hatari on that same hit and never on its own VBL/frame number
(`e VBL` read 19 019 at hit 12 784 — Hatari fires ~6 235 VBLs before the demo's handler first runs).
**But the hit↔frame relation is not constant between the two machines**: exact at hit 2 284 ↔ frame
8 500 (RAM agreement) and still agreeing in state at frame 15 000 (hit 8 784: 97 non-screen cells),
yet at the `$0A` screen-bank phase (a one-time transition: base `$0A0000` at the-st frames
18 160–18 166, then `$09`/`$08` alternating from 18 168) Hatari's hit is **11 884** against the-st's
**11 944–11 951** — ~60 handler executions apart. A late comparison "hit H ↔ frame H + 6 216"
pairs frames ~60 apart: the corridor view in Hatari's two RAM banks at h12784 is a close-wall view,
the the-st's frame 19 000 a receding corridor. **Anchor on demo state** (the screen-bank phase, or
the video counter read at the flip), not on hit arithmetic; the section's RAM is static across
fields, so a RAM diff cannot pin the anchor there either.

Anchored so, the later sections compare as: match at 12 100 ("Call Necronomicon"), 17 000 ("EDGE"),
20 500 ("AMEN."); the 15 000–15 500 row and the 17 500 row **were the VBL-request defect** (stale
base buffer, then the mis-timed credit cards — fixed when the request moved to the wrap: 15 000 /
15 250 / 15 500 show the icosahedron turning, 17 250 "GRAPHICS", 17 500 "Lancelot Owl"; the static
hold 14 997–15 703 is gone because it was the defect), and the **late 3D corridor 18 167–20 025**
was the video-base rule's (now shown). **Still differing:** 11 100–11 700 (terrain, mesh shape +
colour) and 12 400–13 200 (cloth flag, wave phase) — both double-buffer by the base latch, neither
is the VBL rule's, and their RAM agrees. The rows past 18 000 were compared ~60 frames apart
(above) — re-anchor them on state before calling them defects. Held title cards (static digests):
9 545–9 700, 11 780–12 148, 15 819–16 736, 16 812–16 864, 17 254–17 306, 17 535–17 586.

**The late 3D corridor's raster routine (18 167–20 025).** Low-res, `$FF820F = $30` (256-byte line
stride), two banks `$090000`/`$080000` flipped in the **top border** (the-st line ≈5.8; Hatari HBL 5 /
cycle ≈456, right after the XOR blit) by `eori.w #1,($25858)` + `move.w (a1),$FF8200`
(`$255CA`/`$255CE`), which toggles the long at `$25858` the fills take their dest from
(`a6 = [0x25858] + $63A0`) — base register and draw target agree by construction (see the reload
point at the end of this file for why the display still shows the wrong bank). Per
field: a `$FF8207 == $75` wait at `$20B02` (both machines leave it at display line ≈117, counter
`$097500`); 82 one-per-line palette blocks `$20B4E…$25596` (ramp at `$2F6C0 + $A0 = $2F760`, the
same words in both machines' RAM); 23 `subq.b #1,($FF8207)` inside the display (display lines
≈108–130, one per line); an XOR blit `$25598` (src bank+6 → dst bank+`$106`, X 20, Y 117, X inc 8,
Y inc `$68`, HOP 2, LOP 6, BUSY|HOG) stalling the CPU to the field end. The renderer finishes at
field line ≈115 (display line 52.5) while the probe frame boundary is field line 106 (display line 43
— `va = base + $2B0E`) — a boundary RAM dump catches the drawing mid-flight (a sparse bank there is
not a failed draw). At frame 19 000
non-screen RAM agrees with Hatari to 0 bytes (the section's RAM is static across fields), so the
guest state is right and the picture wrong.

**The STE counter store law (landed).** `WriteVideoCounter` in `SystemControlUnit.Raster.cs` / `.cs`:
a store to `$FF8205/07/09` before the line's fetch window opens (or on a blanking line) moves the
counter at once (`lineBase = written − 2·words`) and folds into `_fieldVaOffset` so it persists
across the field; inside the display or its right border it is held in `_vaPendingDelta`, applied
at `EndRasterLine` after the line's own step (the current line's fetch keeps the old address, the
next line starts from the written value), persists until the frame reload, and `VideoAddressAt`
answers the delayed value (Hatari `Video_ScreenCounter_WriteByte`/`ReadByte`,
`VideoCounterDelayedOffset`; its comments name the Braindamage demo). Design:
`design/system-control-unit.md` §9, `design/beam-raster.md` §4.5. Witness: `check-counters`
`TheCounterWrites` mid-window store row (red on the parent: next line `$067B60` vs `$060160`);
`check-counters` 15, `check-beam` 36, `check-picture` 23, `check-io-widths` 75, `check-io-polls` 66,
`check-scu-trace` 9, `check-mfp-trace` 9 ok; folds unmoved (colour `90dd15a9…`/`d9c67e7d…`, mono
`f51dbedf…`/`fd8dcfd0…`). Measured effect on the section: the bottom 82 lines now show the intended
per-line ramp instead of one grey band; the terrain/flag pictures are byte-identical (no counter
writes there).

**The late section's frame timeline (measured).** The loop: flip (`$255CA`, HBL 5 / cycle ≈456,
`eori.w #1,($25858)` + `move.w (a1),$FF8200`) → frame job `$2015C` (palette load, zero fill, 13
blitter blits, 351 unrolled `movem.l` row stores covering screen rows 0–117, then the span renderer
`$25A40`/`$26B00`) → wait loop `$20B02` (`$FF8207 == $75`) → 82 palette blocks (`$20B4E…$25596`,
1.000 line each) → XOR blit `$25598` (2 340 words at 12 CPU cycles a word, stalling the CPU ≈55
lines) → `STOP #$2300`; the `$0c3062` handler resumes the loop at the flip (`$255C6`), so the handler
entry (HBL 0 / cycle 136) is not the frame job. Phases agree within a line for wait exit → palette →
blit → flip (st display lines 117.2 / 118+ / 199.9 / 5.8; Hatari subq1 HBL 180 cyc 444, first
palette write HBL 181 cyc 76, XOR blit HBL 262 cyc 444, flip HBL 5 cyc 456). The **drawing part**
is a beam race in both: Hatari flip→wait entry 120.8 lines (ends display line ≈64), the-st 109.5
(ends ≈52.5) — the-st ~11 lines ahead; the fills arrive at display lines ≈31–52, after the beam.
Bank contents at the-st frame 19 000 boundary (display line 43, mid-draw): the drawn-and-displayed
bank `$090008` holds the floor band rows 118–199 + wireframe, the other `$080008` the whole corridor
(16-colour palette at `$20026`).

**The screen banks' layout, and the reload point that makes the display show the wrong bank.**

- **Layout — group-interleaved, not planar.** Each 256-byte row is 20 groups of 4 plane words:
  word `4·g + p` of the row is plane `p` for pixels `16g … 16g+15`, big-endian. Decoding
  plane-major (`plane·20 + w`) turns the spans into plausible **vertical bars on both machines**
  and has been read as content ("both banks have walls") — decode, then check the wireframe spans
  come out as thin diagonals and count wall pixels. Palette `$20026` = 8 × `0x009` (dark blue) then
  `0x99a 0x223 0xaab 0x334 0xbbc 0x445 0xccd 0x556`; walls are palette index **10** — ≈15 500 px in
  a drawn bank, ≈100 in a wireframe-only one. `scripts/decode-bank.py <ram.bin> <baseHex> <palHex>
  <out.png>` decodes one bank of a 1 MiB dump.
- **What the banks hold at the boundary dump (frame 19 000, field line 106) — measured before the
  FRAME-gated base rule.** Base `$09` (the bank the beam reads) = wireframe only; `$08` = the
  completed corridor. The XOR blit `$25598` (ticks 156–206) is what turns the wireframe bank into the
  corridor (index-10 px 107 → 16 368); the flip then switches the base to the OTHER bank, whose job
  erases and redraws it (zero fill `a6 = [0x25858] + $63A0` downward, then the movem column stores).
  Before the rule the flip applied inside the same field, so the beam read the bank being erased and
  the tube picture showed no walls in rows 0–117 (≈99 % background in every sampled frame of the
  section); with the rule the beam reads the bank the previous field completed, and the corridor
  shows.
- **The model's counter starts at row 0 at `FirstActiveLine` (63): display row = field line − 63**
  (checked: line 73 → `$080A0C`, row 10; `$FF8207/09` track it).
- **Reload point (landed — the `FRAME` gate).** Silicon: the base latches have one reader, the video
  counter's reload path, gated by `FRAME` (sheet 20) — "the value written is invisible until the next
  frame boundary" (`research/gstmcu-silicon-implementation.md` §5.3, §5.5 step 4). The model's reload is
  the wrap block of `EndRasterLine` (`_frameVaBase = VideoBase & 0xFFFFFE`, `_fieldVaOffset = 0`, pending
  delta cleared); `BeginRasterLine` samples nothing; `Launch()` opens the field with the same reload
  (so the latches a bench wrote before the machine ran are the first field's base). Hatari reaches the
  same rule from the other side: `Video_ScreenBase_WriteByte` only stores `$FF8201/03/0D` and
  `Video_RestartVideoCounter` reloads `VideoBase` and the counter at HBL 310 (50 Hz) / 260 (60 Hz) — a
  store at HBL 5 applies to the next field. What the defect was: `BeginRasterLine` did
  `if (!_v) _frameVaBase = VideoBase & 0xFFFFFE` on every border line (0..62, 263..312), so the flip at
  line 5.8 applied inside the same field (counter already `$080000` at line 12) and the beam scanned the
  bank the job was erasing.
- **Effect of the rule.** The corridor shows: frames 18 800–20 000 display the filled walls
  (yellow/lavender panels) and the cyan-violet-orange floor band; frames 11 100–13 200 stay
  byte-identical. Witness `check-counters` `TheVideoBaseLatches` (17 ok). Harness rows that wrote the
  base after launch and read in the same field were re-based: `CounterChecks.Bench` launches at its
  first `RunTo`; `CheckBeam.Bench.Setup` and its hidden-400-line row write before the machine runs;
  `IoPollChecks` video-poll row, `RegisterChecks` counter-triple row, `IoWidthChecks` video-counter pair
  and `VideoOracleChecks` `scn.linewidth.stride` read one field later (50 Hz 641 024 ticks, 60 Hz
  534 416, mono 501×896).

**The terrain (11 100–11 700) and cloth (12 400–13 200) "shape/phase difference" is an anchor
offset, not a rule (ask C, 2026-12-25, record `the-st-492-after-the-anchor-drift.md`).** The demo's
own counters read 31 fields apart at the terrain (`$1FFE`: the-st 11 100 `$00A4` vs Hatari h4 884
`$0085`) and 44 at the cloth (`$604F`: the-st 12 400 `$66` vs h6 184 `$92`). At equal counters the
state agrees: the-st **11 069** ↔ h4 884 — displayed bank `$0B3E00` (terrain alternates
`$0A3E00`/`$0B3E00`, cloth `$021C00`/`$031C00` with stride `$30`) byte-identical, diff 951 bytes
(the bank being drawn); the-st **12 356** (`$604F = $92`) ↔ h6 184 — same cloth shape. **The offset is not one section — the per-field loops are locked and the 22 fields are made in two transitions**
(#544, record `docs/handoffs/the-st-544-after-dotsphere-entry-drift.md`). With the #492
anchor `F = hit + 6 215` (the-st probe sample at raster line 157.8 of a field, Hatari's per-field
probe at the wrap: single events can differ by 1 by phase alone; only differences ≥ 5 are real):
- frame 7 500 both agree (`$74 = $29382`, `$D9C4 = $01FE`, `$2742A = $012C`);
- **+10 before the ball section**: late-3D hook `$29382` ends the-st 7 536 / Hatari 7 541; `$215E2`
  installed 7 568 / 7 577; `$215E2` ends 8 119 / 8 127; ball hook `$2743A` installed 8 179 / 8 189;
- **locked**: ball countdown `$2742A` 300 fields on both (8 179→8 479 / 8 189→8 489); `$D038`
  section `$D9C4` 510 iterations, 1 a field, 515 / 516 fields install-to-end (8 988→9 503 /
  8 997→9 513, offset stays 10); dot-sphere `$922` 498 fields at 2 fields an iteration (#540);
- **+12 in the dot-sphere entry**: 9 503 / 9 513 → loop start 9 732 / 9 752 (hook `$828` at
  9 732 / 9 752, `$922` first drop 9 733 / 9 756): the-st's 9 514–9 543 30-field `jsr $100` wait
  (Hatari 9 525–9 555), depacker 9 544–9 594, `$836` copy and init tables 9 600–9 699 (`$D9C4 =
  $41` 9 601–9 605 / 9 619, `$D71E` 9 682–9 685 / 9 706 — data, not counters), `$732` fade 9 700–
  9 728 / 9 721–9 751, `$74E` tail 9 729–9 731, loop 9 732.
- **why**: the demo counts *fields* — `jsr $100` is `clr.w $14; tst.w $14; beq; rts` (`$C30D6`
  writes `$14 = $FFFF` every VBL; vector `$70` = `$C3062`, tail `jmp (a0)` through `$74`), and the
  hook-cleared flags (`$D9CA` in `$D9CC`, `$864` in `$828`) are the same rule. The transitions run
  inside the VBL chain while the main sits in `bra.s $213D0` (PC sampled `$213D4` through the
  `$215E2` phase), so a step whose work sits on the field edge slips one field on the slower core
  (24 clocks over the 154 724-clock dot-sphere render, #540); the locked loops take their scripted
  field count on both. Nothing in `src/TheST.Machine` moves.

**#540 — the render is measured equal on both machines, so the dot-sphere render is not where the offset enters** (record `the-st-540-after-contention-render.md`):
the section's loop `$792…$7F4` renders two buffers an iteration and waits on a VBL **flag** (`$828`,
vector `$74`, sets `$864 = −1`; `bsr $818` is `tst.w $864; bpl; clr.w $864`) — overrun = free-run —
and its render `$7B0`→`$7DC` is **154 724 clocks = 302.195 lines of 313**: 146 080 instruction-entry
(16 169 instructions; the unrolled block 2 012 × 72 = 144 864 + outer 73 = 1 216, every delta = the
MAME listing charge) + **8 644 one HOG blit** (`$7BA`→`$1254`: LOP 0, X 12 × Y 180 at `$A6CA6`,
2 160 × 4 = 8 640 + 4 grant take) + **0 video/sound contention** (external slot = CPU every 16-tick
window, internal slot = the fetch: 15 120 words over 189 display lines, none charged). Hatari,
measured directly with `e CycleCounter` at those PCs, is **154 748 clocks (+24, 0.016 %) = 302.24
lines**: it does not cross either; both loops lock at two fields an iteration (320 500 vs 320 524).
The offset is already in the section's own counter **`$922`** (`subq.w #2,$922`) on entry: at frame
10 000 the-st 230 vs Hatari 252, both `$74 = $828`, and equal `$922 = $01F2` at 8 500/9 000/9 500 —
22 fields made **before** the section (#544's answer is above: two transitions, not one section). `$1FFE` is a stale word before the
terrain's hook `$810A` is installed (it reads `$0046` on both at 8 500–10 000 and is the old grid's
"gap 0 at 10 000" — invalid). Anchor terrain/cloth on the demo's counters (`$1FFE`, `$604F`) or the
bank phase, never on `hit + 6 216` (gap +22 by 10 000, +23 at 10 500, terrain's `$1FFE` reset
10 936 vs 10 967, +44 by 12 400).
