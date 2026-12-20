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
- **#452**: `AckStrobe` answers on the CPU clock's 4-tick grid one full bus cycle (16 ticks =
  4 clocks) after the assertion; a phase-0 assertion costs 6 clocks because the shared `MD` wire
  collides with video group deliveries at phase 0 mod 16. The external-slot grid is load-bearing
  for that reason; the harness `BusDriver` reads `MD` by instant too. All three are documented in
  `design/system-control-unit.md` §3/§5, `design/cpu-core.md` §5, `design/timers-and-events.md` §5.
- **#467** (sibling, in flight at #472's writing): shared `MD` read by sequence, answer formula on
  the 4-tick grid; `docs/handoffs/the-st-467-md-wire.md`.

The traps that recur: a starter killer that changes guest speed moves calibrated fixtures rather
than laws (EmuTOS's timeout machine: `check-disk-mediach`'s `DesktopFrame` moved 939→1124 colour
and 929→894 mono on #452); an interrupt taken at a different instruction is timing, not code; the
prefetch PC (`M68000.PC` = `_au`) is not the executing address; `LineGeometryAt` is ±4.
