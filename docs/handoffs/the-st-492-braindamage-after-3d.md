# #492 — braindamage after the 3D part: state-matched anchors and the late section's picture (brief, third sitting)

> **Rewritten 2026-12-23, after the third sitting**, on `origin/main` `4611967b` (records
> `the-st-492-after-the-late-3d.md`, `the-st-492-after-the-counter-store.md`). The
> owner's sentence (sitting round 3, verbatim): *"on the braindamage demo, several
> sections of the demo don't work properly after the 3D part : the white and blue
> floating flag is half displayed for example, some screens are completely broken, a late
> 3D part is not displaying properly. I think you would compare screens of an hatari
> execution with this machine execution after the last point you compared until now"*
>
> **Load `the-st-machine-debugging` first** — and its `references/braindamage-map.md`,
> `references/tools.md`, `references/process.md`. `the-st-handoffs` governs the landing.
>
> Landed so far: the ball section 8488–8987 (fix `2188e418`: the video base is sampled at
> the frame reload; `check-beam` witness 12; folds unmoved); the STE video-counter
> store rule (#492 slice 2: a store inside the display is held to the line's close and
> persists across lines until the frame reload, reads answer the delayed value;
> `check-counters` row 15, red on the parent; folds unmoved). **What this sitting also
> found: the `$0c3062` hit is not a reliable frame anchor past ~frame 18 000 — it drifts
> by ~60 hits by the late section.** The program below is what is left.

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
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset check-host-reset check-counters; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

Expected readings (re-taken on `4611967b`, 2026-12-22):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          83 ok
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
check-counters     15 ok     (14 before the counter-store row, #492 slice 2)
```

(`check-probe` ~25 s; the others are seconds; a count that is off is a stale harness
binary — rebuild `tools/validation-harness/validation-harness.csproj`, not the model.)

## 1. What the tree hands you (measured on `4611967b`)

**The anchor drifts — anchor on demo state, not on hit arithmetic.** The-st's `$0c3062`
ring counts one hit per field (14 784 hits over frames 6 217–21 000: hit = frame −
6 216), exact at hit 2 284 ↔ frame 8 500 (RAM witness) and still agreeing in state at
frame 15 000 (hit 8 784: 97 non-screen cells differ). But at the **`$0A` screen-bank
phase** (a one-time transition: base `$0A0000` at the-st frames 18 160–18 166, then
`$09`/`$08` alternating from 18 168) Hatari's hit is **11 884** while the-st's is
**11 944–11 951** — ~60 handler executions apart. So "hit 12 784 ↔ frame 19 000" (the
late-section comparison) compared frames ~60 apart: the corridor view in Hatari's two
RAM banks at h12784 is a close-wall view, the the-st's frame 19 000 a receding corridor.
The record's "section timeline differs" rows (15 000–15 500, 17 500) must be re-anchored
before being called defects (at 15 000 the RAM state agrees although the screens differ
— matrix text vs outlines — so that row is probably a real picture difference).

**The late 3D section (18 167–20 025), measured:**
- Low-res, `$FF820F = $30` ⇒ 256-byte stride; base alternates `$090000`/`$080000` per
  field; the loop is flip (`$255CA`, HBL 5 / cycle ~456) → frame job `$2015C` → wait
  `$FF8207 == $75` (`$20B02`) → 82 per-scanline palette blocks (`$20B4E…$25596`, ramp
  `$2F760`) → XOR blit (`$25598`: src bank+6 → dst bank+`$106`, X 20, Y 117, X inc 8,
  Y inc `$68`, HOP 2 LOP 6, HOG) → `STOP #$2300`; the `$0c3062` VBL handler resumes the
  loop at the flip (`$255C6`).
- **Phases match within a line** for the wait exit → palette → blit → flip: Hatari
  subq1 HBL 180 / cycle 444, first palette write HBL 181 / cycle 76, XOR blit HBL 262 /
  cycle 444, flip HBL 5 / cycle 456; the-st display line 117.7, 118+, 199.9, 5.8
  (display line = HBL − 62; the wait exit reads `$FF8205/07/09 = $09/$75/$00` in both).
- **The drawing part (flip → wait entry) is a beam race in both**: Hatari 120.8 lines
  ending at display line ~64 (HBL 126 cycle 232); the-st 109.5 lines ending at display
  line ~52.5 — the-st runs ~11 lines *ahead* of Hatari, and both finish after the beam
  has scanned the top of the screen. So "the fills are not in the displayed bank at the
  field's start" is not by itself a defect.
- The-st frame 19 000 boundary dump (display line 43, mid-draw): bank `$090008` (the one
  being drawn and displayed) holds the floor band (rows 118–199, `$FFFF`) and wireframe
  spans; bank `$080008` holds the whole corridor (walls, floor, sky, palette `$20026`).
- The counter-store rule (#492 slice 2, landed) turned the frame-19 000 field's bottom
  82 lines from one flat grey band into the intended per-line ramp gradient (~38 % of
  active pixels change per frame); the terrain/flag pictures are byte-identical (those
  sections do not touch the counter).

**The anchored comparison table (second sitting; re-anchor the rows > 18 000 on state):**
11 100–11 700 terrain shape+colour differ; 12 100 match; 12 400–13 200 cloth flag phase
and palette differ; 13 600–14 500 same shape/palette differs; 15 000–15 500 timeline
(state agrees at 15 000); 16 000–17 000 same shape, 17 000 match; 17 500 timeline;
18 000 cube same shape; 18 200–20 000 the late corridor; 20 500 "AMEN." match.
Colour-only differences are not evidence (PPM 3-bit cube; Hatari `screenshot` cannot
show a per-scanline palette).

## 2. The asks, in order

**B. State-matched compare of the late section (the main ask).** Pick the anchor by
demo state, not hit number: read `$FF8205–09` (`m w 0xff8205-0xff8209`) at the flip in
Hatari and the same counter read in a `ReplayProbe` run, or match the bank phase
(`$0A`/`$09`/`$08`). Then compare **what the beam sees** in display lines 0–64: the-st's
tube picture at the same flip frame vs Hatari's rendered field (its screenshot collapses
the per-line palette, so compare pixel *indices* through the RAM buffers: decode
`$080000`/`$090000` at stride 256 with palette `$20026`, and the-st's `--ram-at F` dump
at a frame boundary that is past the fills, e.g. F = flip frame + 1). Decide between:
(a) the fills target the other bank than the flipped base for one parity, (b) the XOR
blit's partial-word pass (`X inc 8`, 20 words a row over 117 rows, XOR with the line
above) corrupts the displayed bank after display, (c) a real difference in the raced
top 60 lines only. Witness: the counter read at the flip and the two banks' row
descriptors on both machines at the same demo state.

**C. Terrain (11 100–11 700) and flag (12 400–13 200).** Unchanged by the counter rule.
Compare RAM at the anchor *by state* first (`--ram-at F` against Hatari's per-hit
`savebin`); then look for per-line palette or counter writes in the sections' code (a
trace hunt for `8240`/`8207` targets), or the same beam-race measurement as §1.

**D. Timeline rows (15 000–15 500, 17 500).** Re-anchor on demo state (find a RAM cell
that advances per frame; or the screen-bank phase) and re-compare before calling them
defects.

**Ruled out already (do not re-derive)**: the #452 crash at 9 456 / parked halt at
`$31A`; the #467 answer rule up to hit 5; audio (#450/#451); the ball-section base
reload (`2188e418`); the counter-store rule (#492 slice 2).

## 3. The bar to reproduce

- Replay to 11 000 (`--frames-csv`, digests): `pc=002014`, 155 166 054 instructions,
  `machineTime=7 051 264 000`, `$21634` ring 550 hits (frames 7 569–8 118).
- Replay to 21 000: `pc=029db2`, 286 230 268 instructions, `machineTime=13 461 504 000`.
- `check-counters` 15, `check-beam` 36, `check-picture` 23, `check-io-widths` 75,
  `check-io-polls` 66, `check-scu-trace` 9, `check-mfp-trace` 9 ok.
- Folds: colour `90dd15a9…`/`d9c67e7d…` (desktop 1121), mono `f51dbedf…`/`fd8dcfd0…`
  (desktop 891) — a moved pair is the owner's blessing.
- `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` PASS on the clean
  committed tree.

## 4. What the fix costs in pair terms

A `src/TheST.Machine` change moves the pair only if the boot's VBL hook samples the
counter/base (`check-scu-trace`/`check-mfp-trace` boot goldens). Quote both boots'
`boot --frames 1400` Debug pairs before asking; a moved pair is the owner's blessing.

## 5. Traps

1. **The `$0c3062` hit drifts from the demo frame** (by ~60 by frame 18 000): anchor on
   demo state (bank phase, counter at the flip) and quote both.
2. **Hatari `screenshot` collapses a per-scanline palette** (its BMP at hit 12 784 holds
   greys absent from the `$2F760` ramp); compare pixel indices through the RAM buffers
   (stride 256, palette `$20026`) or geometry.
3. **The probe's `frame` boundary is the END of the slab** (`Engine.Run(frame ×
   641 024)`): `--ram-at F` and the trace rows tagged `F` cover `(F−1)·641 024 … F·641 024`
   ticks; the trace's tick 0 is field line 96.09 in this section.
4. **The demo's loop ends in `STOP #$2300`** and the `$0c3062` handler resumes it at the
   flip (`$255C6`); the handler entry is HBL 0 / cycle 136 — it is not the frame job.
5. **A `:once` Hatari breakpoint fires at the first execution after arming** — in a
   transition frame that can be mid-loop; arm the next marker from the flip's file
   (`hatari-frame-timeline3.py`).
6. **Hatari is realtime only**: `--fast-forward` loops the AMEN starfield; hex needs
   `0x`/`$`; the control socket wants `hatari-debug`/`hatari-option` prefixes; `--picture-at`
   frames beyond `--frames` are silently absent; `--no-digest` leaves `sha16` as `-`.
7. **A Debug probe is ~6× slower** than Release — never replay in Debug.

## 6. Reading list

- `docs/handoffs/the-st-492-after-the-counter-store.md` — this sitting's record: the
  counter-store rule and witness, the frame timeline of both machines, the anchor drift.
- `docs/handoffs/the-st-492-after-the-late-3d.md` — the anchored comparison and the
  section table; `the-st-492-after-the-frame-base.md` — the ball section.
- `the-st-machine-debugging` — SKILL.md, `references/braindamage-map.md`,
  `references/tools.md`, `references/process.md`.
- Hatari source: `/opt/data/the-st/hatari/src/video.c` —
  `Video_ScreenCounter_WriteByte`/`ReadByte` (its comments name the Braindamage demo),
  `Video_RestartVideoCounter`.
- `design/system-control-unit.md` §9 (the counter rule), `design/beam-raster.md` §4.5,
  `design/blitter.md` §5–§6, `design/machine-debugging.md`,
  `design/emulator-limitations.md`.
