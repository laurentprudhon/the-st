# #452 — after-record: the braindamage 3D part — the blank is an address error in the demo's display list, the flicker is in the machine's own fields, and Hatari passes the spot

> **Investigation record — #452 is OPEN; no source change landed.** Written 2026-12-20 on `origin/main`
> **`04955d1f`** (with #430 `3fcc9bca` merged), branch `452-3d-flicker`; this commit is **docs only**.
> The brief was re-read on the tip and revised for the remainder
> (`docs/handoffs/the-st-452-3d-flicker.md`); the evidence files named below are kept outside scratch at
> **`/opt/data/cache/stuck2-452/`** (decoded double-sided `.st`, trace excerpt, call ring, frame digest
> CSV, captured tube pictures, Hatari oracle screenshots and timeline, the scratch probe sources).

## 1. What was reproduced, and what the halt is

**Reproduction is deterministic without a Host.** `boot` (or the scratch probe) with disk A and
`--insert-at 2300:<B>.msa` reaches the 3D part and stops at **frame 9456 — 82,937,682 instructions**
(the owner's sitting: 161,108,754 instructions, frame 24 660 — the same demo-relative frame,
7 156 frames after B was inserted; B went in ~frame 17 500, ~94 M instructions, on that sitting).
B must be **present** when the loader's poll checks the word at `$F01FE` (`cmpi.w #$DF39,$F01FE`); with A
still in the drive the loader spins at `$07FD54` and nothing else happens.

**The halt path is the boot loader's catch-all, entered by an address error in the demo's 3D display-list
loop.** The loader's vectors 2–25 all point at `$00000302` (`STOP #$2300`); `$302` falls through into
`$306`, which masks interrupts (`#$2700`), copies palette entry 0 over entries 1–15 (`$FF8240` fill,
`dbra d0,$314`) and parks on `BRA.S *` at `$31A` (the harness's `pc` reads `$00031e`, two bytes past
the branch, the live dump's `_au=$31E`, `_ird=$60FE`). That is the blank screen; the CPU is not halted.

The faulting instruction, from the frame-9452..9456 trace (`stprobe --trace 9452:9456`):

| clock | pc | what |
|---|---|---|
| 6060587976 | `022930` | timer-B handler (`$21684`) starts the frame job's display-list pass: `D0=6`, `$229A8=$22030` |
| 6060922456 | `02168c` | handler `rte` — resumes the main thread inside the shared bytecode interpreter (`$1Bxx`/`$25xx`/`$22Axx`) |
| 6060930088 | `007ffe` | `rts` pops **`$2299c`** — the display-list loop's post-`jsr` continuation, with the loop globals stale (`$D0=0`, `$229A8=$2206C`) |
| 6060930216 | `02299c` | `movea.l $229A8(pc),a0`; `0229a0 subq.w #1,$D0` ($0000→$FFFF); `0229a4 bne $22962` taken |
| 6060930700 | `022970` | `move.l 0(a1,d0.w),d0` with `d0=$FFE1` → EA **`$2204D` (odd)** → **address error** (vector 3 = `$302`) |
| 6060931400 | `000302` | `stop #$2300`; a timer-B interrupt wakes it → `$306` → blank palette, `$31A bra.s *` |

The display list itself ran to its normal end (`$229A6 rts`), so the loop was re-entered at `$2299C`
from a `rts` in the main thread — not called — and read the `$2206C` vertex/sine table as a seventh
face record. The loop is not re-entrant, and the main thread and the timer-B frame job share the same
interpreter and the same stack.

**The oracle says the demo is not supposed to halt there.** The vendored Hatari 2.6.1-devel build
(`/opt/data/cache/hatari-build/src/hatari`, SDL libs in `/opt/data/cache/sdl-prefix/lib`, SDL dummy
video, sound off) was run on the same machine size (STE, 1 MB, 8 MHz), the same EmuTOS-UK image and
the same two store `.msa`s, **in realtime**, with disk B swapped into drive A through the control socket
(`hatari-option --disk-a <B>`) at the instant the loader's poll reads `c60a` at `$f01fe` (wall 43.6 s).
The the-st crash instant is 143.3 s after the swap; Hatari at **150.4 s and 165.4 s after the swap**
still runs (`pc=$001334`, `$0010dd22`) and its screenshots show the demo **past** the 3D part ("UTOPOS
NOW!", the fire fractal), not blank. So the halt is **our machine's divergence**, not the demo's end
path or error branch. (`--fast-forward on` is not usable for this guest — it stays on the AMEN starfield
for minutes; realtime is required.)

## 2. The flicker is in the machine's own committed fields

Per-frame digest capture of the committed tube picture (`stprobe --frames-csv` to frame 9460, digest
on) shows the 3D part (~frames 8 400–9 290) with a bad field every ~9–12 frames:

- **51 fields in frames 8 300..9 310 have a digest identical to the field 4 frames earlier**; the gap
  between such fields is 10 (13×), 11 (10×), 9 (10×), 1 (5× — paired), 12 (3×), 24 (2×), 65, 91.
- Captured pictures around one (`/opt/data/cache/stuck2-452/pics/g8616..g8622.png`): field 8 616 is a
  **filled** cube; **field 8 618 is the cube with outlines only — no polygon fills (wireframe)**; 8 620
  and 8 621 repeat the pictures of 8 616 / 8 617; 8 622 resumes forward.
  The digest sequence is `8616 X, 8617 Y, 8618 Z(wireframe), 8619 W, 8620 X, 8621 Y, 8622 …`.

The machine therefore already commits a partial/stale field at roughly one in ten; the host/page path
is not needed to explain the flicker (the page can only paint what the tube commits). The 3D-part
captures `picture-{4600,7000,9000,9450}.ppm` sit beside them (title, "BRAINDAMAGE", the cube).

## 3. What is not yet found — the remaining defect, and where to look

Both symptoms sit at the same mechanism: the demo's frame job runs **inside the MFP timer-B interrupt**
when the palette stream pointed to by `usp` ends (`$2161E` handler, `$21634` heavy path, `$21650` job,
`$21684: bsr $22930`), and Timer B is in **event-count mode on `DE` edges** (`TBCR=$08` = event count,
AER bit 3 selects the edge, `TBDR=$19` then `TBDR=$02` set by `$215E2`/`$21606`; the-st:
`TimersAndEvents.cs` `IsEventField(field) => field == 0x08`, `ApplyInputs`/`CountDe`, `AER` bit 3).
The demo's own cycle/timing puts the main thread and that interrupt in a phase that never collides on
silicon/Hatari; in the-st it collides at frame 9 456 and produces the stale/wireframe field every ~10
frames on the way there. The suspects, cheapest first:

1. **DE-edge / Timer-B phase or period.** Compare the-st vs Hatari at the same guest frames: count of
   timer-B expiries per field, the line at which `$21634`/`$21650` runs, the `DE` record count. In
   the-st `TimersAndEvents.TimerBExpiries`/`DeCounts` are counters the probe can print; in Hatari put
   a breakpoint on `$21634`/`$21650` and read its MFP/Timer-B counters. A one-line phase difference or
   a duplicated/missed `DE` record moves both the palette raster and the frame-job instant.
2. **The blitter's bus hog concurrent with the display list.** `$22930` writes the blitter registers
   (`$FF8A32` destination, `$FF8A2E`=2, `$FF8A36`=3000, `$FF8A38`=1, `$FF8A3B`=0, `$FF8A3A`=1,
   `$FF8A3C=$C0` = BUSY+HOG) right before the six-face loop: a HOG blit steals the bus while the CPU
   runs the rasterizer and the main thread's interpreter. If the-st's blitter grant/HOG cost differs
   from silicon/Hatari (`design/crossings.md`, blitter rows; Hatari blitter vs the-st), main's
   progress relative to the `DE`-clocked Timer B shifts exactly this way.
3. **Timer-B expiry vs the palette stream end.** The heavy path runs at the *negative word* of the
   `usp` stream, i.e. at whichever `DE` edge the list ends on; if the-st's list consumption or the
   handler's `tst.w (a0); bmi` timing is off by one event, the heavy path can land on a field where main
   is mid-stub.

The fix will be **machine-side**, so it moves the folds (`the-st-handoffs` skill: quote both trees, ask
the owner for the bless in the same turn the PR opens, re-bless `check-scu-trace`/`check-mfp-trace`
whichever chains move).

## 4. Instruments and evidence (outside scratch)

- `/opt/data/cache/stuck2-452/braindamage_a_ds.st`, `braindamage_b_ds.st` — **correct** double-sided
  decodes of the two store `.msa`s (82 tracks × 2 sides × 10 sectors = 839 680 bytes). The
  `braindamage_*.st` files in `/opt/data/cache/stuck2-440/` are **single-sided 419 840-byte**
  reconstructions made by the earlier session's throwaway script — do not boot those; the store `.msa`s
  themselves work with `boot --floppy` / `--insert-at`.
- `probe/` — scratch `stprobe` (references `TheST.Emulator`; flags `--frames`, `--insert-at`,
  `--frames-csv`, `--picture-at F,…`, `--trace a:b`, `--ram-at F,…`, `--call-lo/--call-hi/--call-max`,
  `--ring`, `--no-digest`) and `lin` (raw linear disassembler); `probe/hatari_oracle.py` — the
  control-socket Hatari driver (swap at `0x000f01fe == c60a`, periodic `r` + bmp screenshots).
- `trace/trace-9452-9456.txt` (940 KB), `trace/call-lo-300-hi-31c.txt` (the call ring around the jump to
  `$302`), `trace/frames-csv-9456.csv` (digest per frame).
- `pics/` — the flicker sequence `g8615..g8622.png`, the-st's 3D part `pic7000/pic9000.png`, Hatari's
  post-crash-point screenshots `rv6..rv11.png`, `hatari_oracle_timeline.txt`.
- Repro command:
  `stprobe --floppy /opt/data/the-st/store/9079582d5988370c.msa --insert-at 2300:/opt/data/the-st/store/e5afa1ae565c150c.msa --frames 9460 --frames-csv --out <dir>`
  (to 9460 with digest ≈ 2.5 min; `--no-digest` ≈ 95 s).

## 5. Traps that were real

1. **The `stuck2-440` `.st` files are half-disks** (single-sided); they boot A only to a loader spin.
   Use the MSA store entries or `stuck2-452/*_ds.st`.
2. **`--insert-at` frame matters**: inserting B at frame 2300 puts it in the drive before the loader's
   poll of `$F01FE`; inserting it too early (during the A read) or too late changes nothing but the spin
   wait — the poll is `$07FD54` and never ends while the drive still holds A.
3. **Hatari `--cmd-fifo` spams EAGAIN read errors** (hundreds of KB/s in the log); use
   `--control-socket <unix-socket>` (Hatari connects to a listening socket: our script does `accept()`,
   then writes command lines `hatari-debug …\n` / `hatari-option --disk-a <path>\n`).
4. **Hatari screenshots need `.bmp`** in this build (no libpng; `.png` is refused as an unknown dump
   extension); convert with PIL outside.
5. **Hatari `--fast-forward on` does not advance this guest** (AMEN starfield loops); realtime runs at
   43.6 s to the loader poll and passes the the-st crash point at 143.3 s after the swap.
6. **`stprobe` computes the snapshot only when digest or CSV is on**; `--picture-at` needs the snapshot
   (the probe now computes it for those frames).

## 6. Bar

No source change in this commit; the tree's sources are byte-identical to the graded tip
(`git ls-tree -r 04955d1f -- src tools tests '*.sln' | sha256sum` = the record commit's hash). The
next session's fix re-measures the folds on its own tree (`scripts/cpu-shape-check.sh`) and the
`validate.sh` gate; this record needs no gate stamp because nothing in the machine moved.
