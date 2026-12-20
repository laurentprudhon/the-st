# #452 — the braindamage 3D part: the remaining fix — the machine's timing behind the flicker fields and the display-list re-entry

> **Brief for a fresh session — rewritten for the remainder.** The first sitting (2026-12-20) answered its
> two questions and landed **no source change**; read its record
> **`docs/handoffs/the-st-452-after-3d-flicker.md`** first, then this file. Written on `origin/main`
> **`04955d1f`** (#430 `3fcc9bca` merged). Ticket **#452**, parent sitting **#412**; prior freeze record
> #440 (`the-st-440-after-halt-spurious.md`). The **branch `452-3d-flicker` exists** and holds the
> record: **do not create a worktree** — `cd /opt/data/the-st-wt/452-3d-flicker`. Evidence outside
> scratch: **`/opt/data/cache/stuck2-452/`** (correct double-sided `.st`, trace excerpt, call ring,
> frame CSV, captured pictures, Hatari oracle run, the scratch probe sources).

## 0. Setup, and the readings that say the tree is whole

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-452; mkdir -p "$TMPDIR"
cd /opt/data/the-st-wt/452-3d-flicker && git fetch -q origin && git log --oneline -1
# (the branch exists; do not run worktree add — if the worktree is missing: git worktree checkout of 452-3d-flicker)
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo; dotnet build TheST.sln -c Release -v q -nologo
H=./tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-picture  | tail -1   # picture PASS — the painted picture is the screen
$H check-view     | tail -1   # view PASS
$H check-frame-rgba | tail -1 # frame-rgba PASS
$H check-host-loop | tail -1  # host-loop PASS
```

The fix is **machine-side** (see §1): it moves the record stream and/or folds, so the bar is
`scripts/cpu-shape-check.sh` (corpus 317 500 both columns, folds, G8, interface) **and** `scripts/validate.sh`,
and the blade carries the owner's bless.

## 1. What the tree hands you (measured on `04955d1f`; full detail in the record)

- **The blank screen is an address error, not the demo's end path.** Deterministic replay:
  `boot --floppy <A.msa> --insert-at 2300:<B.msa>` stops at frame **9456 = 82,937,682 instructions**
  (the owner's live sitting: 161,108,754 instructions / frame 24 660 — same demo-relative frame, 7 156
  frames after B is inserted). Trigger: the boot loader's catch-all vectors 2–25 → `$00000302`
  `STOP #$2300`; its wake falls into `$306` (palette filled with entry 0 = blank, `BRA.S *` at `$31A`).
  The fault: `$22970 move.l 0(a1,d0.w),d0` with `d0=$FFE1` → odd EA `$2204D`; the 3D display-list loop
  (`$2295A`, global `D0` count and `$229A8` next-record pointer) was re-entered at `$2299C` by a
  `$7FFE rts` in the shared bytecode interpreter with stale globals (`D0=0`, `$229A8=$2206C`) after the
  handler's own `bsr $22930` had run the 6-face list to its normal end.
- **Hatari passes the spot: the demo does not halt on silicon.** Vendored Hatari 2.6.1-devel
  (`/opt/data/cache/hatari-build/src/hatari`, SDL libs `/opt/data/cache/sdl-prefix/lib`, SDL dummy,
  sound off, STE 1 MB, EmuTOS-UK, realtime) boots A, swaps B into drive A via its control socket
  (`hatari-option --disk-a <B>`) when guest `$f01fe == c60a`, and at 150.4 s and 165.4 s after the swap
  (the-st's crash is 143.3 s after the swap) is still running and past the 3D part (screenshots: "UTOPOS
  NOW!", fire fractal). So our machine sends the demo there.
- **The flicker is already in the machine's committed tube fields.** Per-field digests during the 3D
  part (~frames 8 400–9 290): 51 fields in 8 300..9 310 repeat the digest of the field 4 frames
  earlier; gaps mostly 9–12 frames (10×13, 11×10, 9×10, 1×5, 12×3, 24×2, 65, 91). Pictures around one:
  field 8 616 filled cube → **8 618 outlines only (no fills)** → 8 620/8 621 repeat 8 616/8 617 → 8 622
  resumes. Machine-side; the host/page can only paint what the tube commits.
- **The mechanism both sit on.** The demo's frame job runs inside the MFP timer-B interrupt when the
  palette stream at `usp` ends (`$2161E` handler; `$21634` heavy path; `$21650`; `$21684: bsr $22930`).
  Timer B is in **event-count mode on `DE` edges** (`TBCR=$08`, AER bit 3 edge; `TBDR=$19` then `$02`).
  The main thread and the timer-B handler share the bytecode interpreter and the stack; silicon's phase
  never collides, the-st's does at frame 9 456.

## 2. The remaining questions, in order

1. **Which timing divergence puts the main thread inside the display list when the timer-B heavy path
   runs at frame ~9 456?** Suspects, cheapest first — each with its confirmation and its killer:
   - **a. `DE`-edge / Timer-B phase or period** (`TimersAndEvents`: `IsEventField == 0x08`,
     `ApplyInputs`/`CountDe`, AER bit 3). Measure the-st (`TimerBExpiries`, `DeCounts`, the field/line
     of the `$21634` entry) beside Hatari (breakpoint `$21634`/`$21650` + its MFP counters) on the same
     guest frames. Killer: identical counts and instants to the digit.
   - **b. The blitter's bus hog concurrent with the display list.** `$22930` starts a HOG blit
     (`$FF8A36=$0BB8`, `$FF8A38=1`, `$FF8A3C=$C0` BUSY+HOG) right before the six-face loop. If the-st's
     blitter grant/HOG cost differs from silicon/Hatari (`design/crossings.md`, blitter bus-grant
     rows), main's progress against the `DE`-clocked Timer B shifts exactly so. Confirmation: a CPU
     cycle/work-count difference on both sides during frame 9 455–9 456; killer: identical bus grant
     timing and the same collision with the blitter idle.
   - **c. Palette stream end vs Timer-B expiry** (`$2162a tst.w (a0)`, `$2162c bmi`): an off-by-one in
     when the list's negative word is consumed lands the heavy path on a different field.
2. **Is the one-in-ten flicker field the same divergence, or a second one?** Witness both against the
   fix: (i) the field digest sequence of the 3D part has no 4-back repeat (re-run the CSV replay);
   (ii) the demo passes frame 9 456 and runs past the 3D part (the replay reaches >12 000 frames
   without `pc=$00031e`, screen shows the next parts). A timing fix that removes the crash but leaves
   the 9–12-frame wireframe/stale field is half of #452; name it so.
3. **Fix, grade, land.** The fix is machine-side: grade it with a row that reads the mechanism (a
   timer-B `DE`-count / expiry-instant row in `check-timers-interrupts`, or a replay/state row) and
   quote the corpus (`317 500 / 317 500`) and the folds (`scripts/cpu-shape-check.sh`); if the folds or
   the trace chains (`check-scu-trace`, `check-mfp-trace`) move, ask the owner's bless in the same turn
   the PR opens, with both trees' boots, and re-bless all four constants + whichever goldens move
   (`the-st-handoffs` skill rules; #440's precedent). Commit only a row and the fix — the scratch probe
   stays outside the tree.

## 3. Instruments

- Replay probe (scratch, source at `/opt/data/cache/stuck2-452/probe/`, references `TheST.Emulator`):
  `stprobe --floppy <A.msa> --insert-at 2300:<B.msa> --frames 9460 --frames-csv --out <dir>` (digest per
  field, ~2.5 min) / `--no-digest --picture-at 8616,8618,8620 --out <dir>` (~95 s) /
  `--trace 9452:9456 --ram-at 9455 --no-digest` / `--call-lo 300 --call-hi 31c --ring 90`.
  Build it in scratch against the worktree's `src/TheST.Emulator/TheST.Emulator.csproj`; never commit it.
- Hatari oracle: `/opt/data/cache/stuck2-452/probe/hatari_oracle.py` (control socket; realtime; swaps
  at `0x000f01fe == c60a`; `r` and `.bmp` screenshots). Do not use `--cmd-fifo` (log spam), `--fast-forward`
  (loops the AMEN starfield) or `.png` dumps (no libpng in this build).
- Store images (the MSA drives: 82×2×10): `/opt/data/the-st/store/9079582d5988370c.msa` = A,
  `/opt/data/the-st/store/e5afa1ae565c150c.msa` = B; correct `.st` decodes:
  `/opt/data/cache/stuck2-452/braindamage_{a,b}_ds.st` (839 680 bytes each).
- Evidence: `trace/trace-9452-9456.txt`, `trace/call-lo-300-hi-31c.txt`, `trace/frames-csv-9456.csv`,
  `pics/g8615..g8622.png` (flicker sequence), `pics/pic*.png` (the-st 3D part),
  `pics/rv6..rv11.png` + `hatari_oracle_timeline.txt` (oracle), record definitions.

## 4. Traps

1. The `braindamage_*.st` in `/opt/data/cache/stuck2-440/` are **single-sided** (419 840 B) decodes of
   the MSAs — booting them gives only a loader spin. Use the store `.msa`s directly or the `*_ds.st`.
2. B must be in the drive when the loader's poll checks `$F01FE` (`cmpi.w #$DF39,$F01FE`); inserting
   too early breaks the A read, and with A still present the loader spins at `$07FD54`. `--insert-at 2300`
   works; any frame between A's load and the poll does.
3. `M68000.PC`/harness `pc` read `$00031e` inside the parked `BRA.S *` at `$31A` (prefetch) — the spin is
   at `$31A`, not `$31E`.
4. The crash frame is frame **9 456** of a replay that inserted B at 2 300; don't anchor on the owner's
   frame 24 660 — that includes his ~94 M-instruction spin before B.
5. The 3D part's `$22930` writes blitter registers and starts a HOG blit; read the blitter registers'
   documented meanings from the repo's own table before guessing what the blit paints.
6. The five §0 checks and the folds are the untouched baseline of `04955d1f`: a host-only change leaves
   them byte-identical; this fix is machine-side, so report every movement rather than explaining it.

## 5. Reading list

- `docs/handoffs/the-st-452-after-3d-flicker.md` — this ticket's record: the crash table, the oracle
  timeline, the flicker sequence, the evidence directory.
- `docs/handoffs/the-st-440-after-halt-spurious.md` — the `TimersAndEvents` reset/IRQ law, the
  `check-mfp-trace` / `check-scu-trace` bless rules, the host-seam recipe.
- `the-st-68000-core`, `the-st-analysis-toolchain`, `the-st-host-layer`, `the-st-perf-measurement`,
  `the-st-handoffs` skills.
- `design/beam-raster.md`, `design/crossings.md` (DE edges, blitter bus grant), `design/timers-and-events.md`,
  `design/validation.md` (G8), `design/host-layer.md`.
- Issue **#452** (the owner's report), issue **#412**'s last comments.
