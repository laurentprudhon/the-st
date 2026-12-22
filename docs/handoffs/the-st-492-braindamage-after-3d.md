# #492 — braindamage after the 3D part: the half-displayed flag, the broken screens, the late 3D part

> **Brief written 2026-12-21 on `origin/main` `c068f707`** (owner's sitting round 3, ticket #412;
> siblings #493 Gods disk 1 and #494 Xenon II disk 2). The owner's sentence, verbatim:
> *"on the braindamage demo, several sections of the demo don't work properly after the 3D part :
> the white and blue floating flag is half displayed for example, some screens are completely
> broken, a late 3D part is not displaying properyl. I think you would compare screens of an hatari
> execution with this machine execution after the last point you compared until now"*
>
> **Load `the-st-machine-debugging` first** — and its `references/braindamage-map.md`,
> `references/tools.md`, `references/process.md`: the demo map, the anchors, the probe's flags and
> the traps are there and are not repeated here. `the-st-handoffs` governs the landing.
>
> **Rewritten 2026-12-22 after the first slice landed** (fix `2188e418`, record
> `docs/handoffs/the-st-492-after-the-frame-base.md`): the ball section 8488–8987 was a machine
> defect — the video base was read at every line start instead of being sampled at the frame's
> reload — fixed and witnessed (§3 suspect 5 is the one that was it). The brief below is the
> program for what is left: the later sections' screens at an anchored VBL compare.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-492; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 492-braindamage-after-3d /opt/data/the-st-wt/492-braindamage-after-3d origin/main
cd /opt/data/the-st-wt/492-braindamage-after-3d
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset check-host-reset; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

Expected readings (re-taken on `c068f707`, 2026-12-21):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          80 ok
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
```

`check-probe` ~25 s; the others are seconds. A count that is off is a stale harness binary — rebuild
`tools/validation-harness/validation-harness.csproj`, not the model.

## 1. What the tree hands you (measured on `c068f707`)

| fact | value |
|---|---|
| last compared point | frames **7 730–7 734**, the timer-B heavy-path anchor `$21634` (call-ring hit 5; `--call-from 7600` numbers hits as the oracle does). The last oracle compare was that bracket's instruction stream: first difference 1 189 instructions to the VBL against Hatari's 1 236 (#467) |
| the 3D part | begins at frame **7 729** (post-#467); the timer-B job's `$21718` sprite loop is 2 248 ticks (562 clocks) an iteration |
| the demo past the 3D part | a 12 000-frame replay passes the old crash and reaches "ORDER UTOPOS" (frame 9 808) and the fire fractal (10 557) (#452 record) |
| the probe at 8 500 frames | `analysis-cli probe --floppy /opt/data/the-st/store/9079582d5988370c.msa --insert-at 2300:/opt/data/the-st/store/e5afa1ae565c150c.msa --frames 8500 --frames-csv --no-digest --picture-at 7735,7900,8200,8500`: `ok`, `pc=02636e`, 122 806 403 instructions, `machineTime=5 448 704 000`; the four 1024×758 pictures are non-black (598 760 / 597 268 / 635 040 / 626 300 non-black pixels) — the demo runs on, nothing halts |
| the instruments | in the tree (#472): `analysis-cli probe`, `analysis-cli trace-diff`, `scripts/hatari-oracle.py`, harness `boot`, `ReplayProbe` |
| the constraint | the title and the image are untouched; analysis/instrumentation first; a `src/TheST.Machine` fix moves the folds and needs the owner's blessing |
| landed first slice (2026-12-22, `2188e418`) | the video base (`$FF8201/03/0D`) is sampled at the frame's reload and while the beam is in the vertical blank, not at every line start (`_frameVaBase` in `SystemControlUnit.Raster.cs`); `check-beam` witness 12; the ball section's frame 8500 now shows the complete ball, matching Hatari at an anchor whose RAM agrees to 18 stack bytes; folds unmoved (colour `90dd15a9`/`d9c67e7d`, mono `f51dbedf`/`fd8dcfd0`) |
| how to compare a screen with Hatari (the method that works) | do not label a Hatari screenshot by a `$0c3062` hit number: that ladder's counter drifts from the frame. Arm the `$0c3062` one-shot from a timer-B hit's `:file` (`b pc=$253e6 :H :once :file c.txt`, `c.txt`: `b pc=$0c3062 :once :trace :file shot.txt`) and compare the-st's RAM + committed picture at the VBL after that hit. Note `picture-F.ppm`'s 3-bit cube clips the STE palette's bit 3: the same colour reads brighter than in Hatari's BMP |
| still to look at (2026-12-22) | frames ~11100–11700 (wireframe terrain), ~12200–13500 (ribbon), 16000–16500 (yellow insect), 18000 (cube) and **18500–20000** are not compared at an anchor. 18500–20000 shows a torn grey block with black gaps and stray lines in the-st while Hatari at `h12776` (approximate: the non-screen RAM matches many hits, so the frame is not pinned) shows a clean grey wipe. The "AMEN." end screen starts ~20500; the replay to 32000 frames ends `pc=029db2`, no halt |

## 2. The measurement — the frames after 7 734, screen by screen

The string is one thing to reproduce: the replay `--floppy A --insert-at 2300:B` (A =
`store/9079582d5988370c.msa`, B = `store/e5afa1ae565c150c.msa`) from frame 7 734 to the end of the
demo, with the per-frame picture digest and a set of screens saved:

```sh
A=tools/analysis-cli/bin/Release/net11.0/analysis-cli
O=/opt/data/cache/scratch-492/replay; mkdir -p $O
$A probe --floppy /opt/data/the-st/store/9079582d5988370c.msa \
   --insert-at 2300:/opt/data/the-st/store/e5afa1ae565c150c.msa \
   --frames 11000 --dir $O --frames-csv \
   --picture-at 7734,7735,7800,8000,8400,9000,9600,10000,10500,11000
$A trace-diff --frames-csv $O/frames.csv      # lag/repeat scan: a digest equal to the row four frames earlier
```

Search the `frames.csv` rows from 7 735 on (− `sha16` is only there without `--no-digest`, so drop
`--no-digest` for this run): which frames repeat an earlier digest, which hold one picture for
several frames, and where the first **wrong** screen sits. Quote the frames, the digests and
`pixelDiff` in the record — a "half-displayed flag" is a picture question, and the first frame
that differs from Hatari's screen at the same anchor is the measurement this ticket exists for.

Then compare with Hatari at the same anchors (`scripts/hatari-oracle.py`, the ladder + swap-poll
flags; the oracle is realtime, ~185 s to hit 5, and `--fast-forward` loops the AMEN starfield —
never use it). **The anchor mapping is the method**: the probe's `--call-from 7600` and the oracle's
ladder both number the timer-B heavy-path hits, so a hit number is a frame-and-instruction anchor
that does not age when the tree moves.

**Ruled out already (do not re-derive)**: the #452 crash at 9 456 / the parked halt at `$31A` (gone);
the #467 answer rule up to hit 5 (the stream agrees there); audio (#450/#451).

## 3. Suspects, in the order to test them, with the observation that decides each

1. **Wrong picture with the right state, or wrong state?** At the first visibly broken frame,
   compare the guest's 1 MiB RAM with Hatari's at the same anchor: probe `--ram-at F` (or `--ram-hit H`),
   Hatari's per-hit RAM dump, then `--ram-a ... --ram-b ...` in `trace-diff` (address classes keep
   stack residue out). Identical RAM with a broken picture ⇒ the **painting** (Shifter/tube/palette,
   the #403–#408 path) — then compare `$FF8260`, the video base and the palette writes at that frame.
   A RAM difference ⇒ the **guest's state**; the differing address names the buffer (screens at
   `$070000`/`$078000`, the work-buffer ring `$247AE` (stride `$177C`), the display list `$22030`,
   the vertex table `$2206C`, the sine table `$24E56`, the stack at `$FEA00`–`$FFFxx`).
2. **The guest's first divergent anchor after hit 5**: walk the `$21634` hits past 5 and compare the
   instruction stream (`--trace` bracket) and the RAM dumps with the oracle. A divergence at the
   heavy path's entry is timer-B / VBL ordering (raster line/cycle the job enters at, whether the
   VBL lands inside the job — the job sets SR `$2300` at `$21636`, so interrupts fire inside it).
   A divergence inside `$214D8`/`$220EA` (matrix/vertex arithmetic) or in a display-list pass
   (`$22930`) is the demo's own arithmetic — find the instruction whose result differs.
3. **The frame job's timing**: #467 moved the loop from 568 to 562 clocks a iteration, so the job
   now finishes ≈6 × 75 = 450 clocks earlier inside its window; the demo is re-entrant by design
   and shares interpreter, stack and the DL globals (`$D0`, `$229A8`). Observation: `--trace 7728:7736`
   (PC stream around the VBL), the per-field instruction counts (probe `frames.csv` column 2) and
   the `$213D0` spin counts against Hatari's timeline JSON; the light timer-B handler writes 4
   palette words a frame from `(usp)` — check the palette at the split lines.
4. **The blitter path**: a half-displayed flag is what a burst whose BUSY/HOG completion the guest
   reads too early looks like (the HOG clear of 3 000 words at `$2168E` is 48 080 ticks; the sprite
   blits at `$21718` are HOG/HOP=2/LOP=3). `check-blitter` is green on the tree — a machine answer
   difference here is its own ticket with a unit row (red on `c068f707` first).
5. **A resolution switch or a video-base write mid-frame** — *LANDED (`2188e418`)*: it was this
   one, in the ball section 8488–8987 (`$24ED4 move.l d0,$FF8200` at line ~105; the video base
   is sampled at the frame's reload, not per line). The same class in the later sections is the
   first thing to check: a `$FF8201/03/0D` store inside the active display must be invisible
   until the next frame, and `$FF8205/07/09` (the writable counter) is the mid-frame one.
   Watchpoints on `$FF8201:FF8205` need a Debug probe (`--watch-from/--watch-to`, cycles.txt).

## 4. Instruments

- `analysis-cli probe` — `--frames-csv`, `--picture-at F[,F...]` (1024×758 P6, the tube's committed
  0RGB through the 3-bit cube), `--ram-at`, `--ram-hit`, `--peek F:ADDR:LEN`, `--trace F0:F1`,
  `--call-lo/--call-hi/--call-max/--call-from/--ring`, `--fdc-log`, Debug-only cycle watch
  (`--read-watch/--write-watch/--watch-from/--watch-to`). A Release probe of 8 500 frames is ~2 min 30 s.
- `analysis-cli trace-diff` — `--st-trace/--hatari-log`, `--ram-a/--ram-b`, `--loop-pc`, `--spin-pc`,
  `--field-anchor`, `--frames-csv`.
- `scripts/hatari-oracle.py` — the ladder, swap poll, trace window, per-hit RAM dumps, `.bmp`
  screenshot (only), timeline JSON, `--self-check` (what the gate runs).
- harness `boot` — `--floppy`, `--insert-at`, `--frames`, `--trace`, `--peek`, `--keep-frames`,
  `--frame-out`, `--screen-out`, `--vdi-log` — the fold authority, not a screen instrument (its
  frame-out is the harness tick slab, not the probe's frame boundary).
- **Does not exist yet**: screen-to-screen alignment of a Hatari `.bmp` with `picture-F.ppm` at a
  guest anchor. A small comparator belongs in `/opt/data/the-st-analysis` or its own ticket, not in
  `src/` — an instrument ticket is its own PR (`the-st-machine-debugging`: an instrument observes).

## 5. The row that would catch it

- A `src/TheST.Machine` defect: the mechanism gets its unit row in the check that owns it
  (`check-phases` 14 ok, `check-bus` 24 ok, `check-blitter`, `check-picture`, `check-beam`, ...):
  red on `c068f707` before the fix, green after (`references/process.md` red-proof rule).
- A demo-state (guest) divergence: the replay is the witness — the frame, the digest, the RAM
  difference against Hatari quoted in the record; no check in the tree grades the demo's screens
  today, and the record says so in one sentence.

## 6. What the fix costs in pair terms

A `src/TheST.Machine` fix moves the guest speed or its state ⇒ `run.digest`/`run.stream` move and
need the owner's blessing (both tubes, the two wake chains, `scripts/cpu-shape-check.sh` constants);
`boot --frames 1400` in Debug on the branch quotes the pair before the ask. A painting-only fix that
restores pixels on the same state may leave the pair intact — measure, do not forecast. An
instrument-only finding moves nothing and lands as its record.

## 7. Traps

1. **Absolute frame numbers are this tree's**: the 3D part's start moved 9 376 → 7 729 with the bus
   fixes; anchor everything on `$21634` hit numbers (the call ring) and quote both hit and frame.
2. **`--no-digest` leaves `sha16` as `-`**: `trace-diff --frames-csv`'s lag scan needs the digests —
   drop `--no-digest` when you want them (roughly halves the probe's speed).
3. **Probe frame boundaries are not raster line 0**; `LineGeometryAt` can differ ±4 for the same clock.
   Compare at guest anchors, not at frame indices alone.
4. **`M68000.PC` is prefetch** (`a bra.s *` parked at `$31A` reads `$31E`); `_au` is the executing address.
5. **A repeated digest is the pattern to record** — the #452 flicker witness was a lag-4 repeat over
   frames 8 300–9 310; a "half-drawn" screen will look like a digest held or repeated.
6. **Hatari is realtime only**: `--fast-forward` loops the starfield; screenshots `.bmp` only; the
   control socket wants the `hatari-debug`/`hatari-option` prefixes; hex needs `0x`/`$`.
7. **A Debug probe is ~6× slower** than Release (cycle watch is Debug-only) — never run a replay in Debug.

## 8. Reading list

- `the-st-machine-debugging` — SKILL.md and `references/braindamage-map.md` (demo map: disks, timer B,
  vectors, heavy path, display list, work-buffer ring), `references/tools.md`, `references/process.md`.
- #452 brief (closing state) `docs/handoffs/the-st-452-3d-flicker.md`; record
  `docs/handoffs/the-st-452-after-the-clock.md`.
- #467 brief/record `docs/handoffs/the-st-467-md-wire.md`, `docs/handoffs/the-st-467-after-md-wire.md`.
- #472 brief/record `docs/handoffs/the-st-472-machine-debugging-workbench.md`,
  `docs/handoffs/the-st-472-after-machine-debugging-workbench.md` (the instruments' contracts).
- `design/system-control-unit.md` §3/§5 (the answer rule), `design/blitter.md` §5–§6 (the grant law),
  `design/machine-debugging.md`, `design/emulator-limitations.md` (the register, before filing a new
  limitation).
