# #492 — braindamage after the 3D part: the terrain, the flag and the section clock (brief, fifth sitting)

> **Rewritten 2026-12-23, after the fourth sitting landed ask B** — `origin/main`
> `ab74ccf8` (Merge #534: the base latches are read only at the `FRAME` pulse; record
> `the-st-492-after-the-base-latches.md`). The owner's sentence (round 3, verbatim):
> *"on the braindamage demo, several sections of the demo don't work properly after the
> 3D part : the white and blue floating flag is half displayed for example, some screens
> are completely broken, a late 3D part is not displaying properly. I think you would
> compare screens of an hatari execution with this machine execution after the last
> point you compared until now"*
>
> **Load `the-st-machine-debugging` first** — and its `references/braindamage-map.md`,
> `references/tools.md`, `references/process.md`. `the-st-handoffs` governs the landing.
>
> **Landed so far** (all merged; all folds unmoved):
> - the ball section 8488–8987 — fix `2188e418`, `check-beam` witness 12;
> - the STE video-counter store rule — `#524`, `check-counters` counter-store row;
> - the video-base rule — `#534` (`ab74ccf8`): `$FF8201`/`$FF8203`/`$FF820D` are latches
>   read only at the `FRAME` pulse (the field's wrap), so a base store anywhere in the
>   field waits for the wrap; the late 3D corridor shows its walls and floor from frame
>   18 500; `check-counters` base-latch row (`check-counters` 15 → 17).
>
> **What is left is asks C and D only**: the terrain (11 100–11 700) and the cloth flag
> (12 400–13 200) still differ from Hatari, and the "section-timeline" rows
> (15 000–15 500, 17 500) are still un-re-anchored. Nothing measured so far says either
> is the same mechanism as the three fixes.

## 0. Setup — the one thing first

The ticket branch has landed and been deleted; **off `origin/main`, a new branch**:

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-492; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 492-terrain-flag /opt/data/the-st-wt/492-terrain-flag origin/main
cd /opt/data/the-st-wt/492-terrain-flag
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset \
         check-host-reset check-counters check-beam check-view check-video check-io-polls \
         check-io-widths check-scu-registers; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

The env exports must be in the same command string as the run (a new shell does not
inherit them and the harness then says "You must install .NET").

Expected readings (re-taken on `ab74ccf8`, 2026-12-23, Debug harness):

```
check-probe         42 ok
check-trace-diff    18 ok
check-fdc           83 ok
check-phases        14 ok
check-bus           24 ok
check-reset         25 ok
check-host-reset    23 ok
check-counters      17 ok
check-beam          36 ok
check-view          96 ok
check-video         32 ok
check-io-polls      66 ok
check-io-widths     75 ok
check-scu-registers 22 ok
```

(A count that is off is a stale harness binary — rebuild
`tools/validation-harness/validation-harness.csproj`, not the model.)

## 1. What the tree hands you

**The demo and the two machines.** Probe floppy `/opt/data/the-st/store/9079582d5988370c.msa`,
insert `/opt/data/the-st/store/e5afa1ae565c150c.msa` at frame 2300. Release replay
takes ~4 min to frame 20 000 (never replay in Debug, ~6× slower). Hatari:
`/opt/data/cache/hatari-build/src/hatari`, the oracle script `scripts/hatari-oracle.py`
(its swap dance injects the second disk), screenshots `.bmp` only.

**Anchors are the open risk.** The `$0c3062` hit counts one per field, `hit = frame −
6 216` at the ball section (hit 2 284 ↔ frame 8 500, exact), still in state at frame
15 000 (97 non-screen cells), **but drifts ~60 by the late section** (at the `$0A`
bank phase Hatari 11 884, the-st 11 944–11 951). The second sitting's table rows were
taken on `hit + 6 216`; the row at 12 100 matched and 17 000 matched, so the drift is
small around 12 000 and grows to ~60 near 18 000. **Anchor on demo state**: read
`$FF8201–03` (the screen-bank phase) and `$FF8205–09` in Hatari with
`m w 0xff8201-0xff8203` / `m w 0xff8205-0xff8209`, and match the same values in a
`ReplayProbe` run (`SystemControlUnit.HeldAt(0xFF8201…)`) — or step to the next matched
screen ("Call Necronomicon" 12 100, 14 500, 17 000, "AMEN." 20 500) and take the local
offset there.

**The second sitting's comparison table** (all rows still un-re-anchored except those
the fixes moved; the-st frame ↔ Hatari hit with `frame = hit + 6 216`):

| the-st frame | Hatari hit | the-st | Hatari | verdict |
|---|---|---|---|---|
| 11 100 | 4 884 | wireframe terrain, dark | wireframe terrain, bright | differs: mesh shape and colour |
| 11 400 | 5 184 | terrain | terrain | differs: shape and colour |
| 11 700 | 5 484 | terrain | terrain | differs: shape and colour |
| 12 100 | 5 884 | "Call Necronomicon" | same | **match** |
| 12 400 | 6 184 | cloth-on-a-pole (4×4 grid), large wave | same grid, smaller wave | differs: wave phase, palette |
| 12 800 | 6 584 | ribbon | ribbon | differs: phase, palette |
| 13 200 | 6 984 | ribbon | ribbon | differs: phase, palette |
| 13 600 | 7 384 | ring outline | ring outline | same shape, palette differs |
| 14 000 | 7 784 | solid silhouette | same silhouette | same shape, palette differs |
| 14 500 | 8 284 | outlines | outlines | same |
| 15 000 | 8 784 | matrix text | outlines | differs: section timeline |
| 15 500 | 9 284 | matrix text | icosahedron | differs: section timeline |
| 16 000 | 9 784 | yellow insect | yellow insect | same shape, palette differs |
| 16 500 | 10 284 | yellow insect | yellow insect | same |
| 17 000 | 10 784 | "EDGE" figure | same | **match** |
| 17 500 | 11 284 | "Lancelot Owl" | "GRAPHICS" figure | differs: section timeline |
| 18 000 | 11 784 | cube | cube | same shape, colours differ |
| 18 200–20 000 | 11 984–13 784 | **fixed in #534** (corridor: walls, floor, per-line ramp) | corridor | now agree |
|20 500 | 14 284 | "AMEN." | "AMEN." | **match** |

Colour-only differences are not evidence: the probe's PPM is a 3-bit cube (clips the
STE palette's bit 3) and Hatari's `screenshot` collapses a per-scanline palette. State
that agreed at 15 000 (97 non-screen cells) while the picture differed (matrix text vs
outlines) is the shape of a real picture difference, not drift.

**Bank layout and palette** (needed if the picture is the subject): the low-res bank
is group-interleaved — 20 groups × 4 plane words per 256-byte row
(`row + 2*(4*g + plane)`), palette `$20026` (8× `$009`, then greys `$99A $223 $AAB $334
$BBC $445 $CCD $556`), the late section's ramp at `$2F760`; a planar decode reads as
grey bars in both machines (a false lead of the third sitting).

**The late section's timeline is documented** (records below) and is not the ask; do
not re-derive the phases. The palette-block and ramp machinery of that section is
`$20B4E…$25596` with the ramp at `$2F760`.

**Also measured, to keep**: the demo's VBL handler is `$0c3062` (one hit a field; it
resumes the loop at `$255C6`); the demo's frame jobs end in `STOP #$2300`; model line
of the probe boundary (tick 0 of slab `F`) is **106.12** (display line 43.12); the
active window is lines 63…262, display line = HBL − 62 on Hatari's side.

## 2. The asks, in order

**D first — it is the cheap discriminator and it decides C's shape.** The three
"section-timeline" rows (15 000, 15 500, 17 500) are the-st showing a later section
than Hatari (matrix text vs outlines, "Lancelot Owl" vs "GRAPHICS"). Two readings:
(a) the demo's own section clock in RAM differs between the machines (a timer count,
a frame counter the guest keeps), or (b) the table's anchor is wrong there and the
sections actually agree. Measure the guest state at the same anchor (the bank phase /
a RAM cell that advances per frame) on both machines, and the demo's own frame/section
counter if it keeps one (read the code of the section's entry). If the state agrees
and only the picture differs, re-anchor; if the state differs, the clock is the ask —
look for the demo's timing source (timer B / VBL-counted loop) and check the model's
values against the machine state.

**C — terrain (11 100–11 700) and cloth flag (12 400–13 200).** Both unchanged by the
three fixes (their pixels are byte-identical pre/post `#534`). Start with state, then
picture:

1. Anchor by demo state at the row (bank phase `$FF8201`/`$FF8203`, counter
   `$FF8205–09`, or the nearest matched screen's local offset), then compare the
   non-screen RAM cells (the second sitting's diff grouped `other`, `graphics`,
   `dma-sound`, `stack`): **agreeing state + differing picture ⇒ drawing/raster;
   differing state ⇒ the demo computed something different** (check what the section
   computes: the mesh/terrain is a wireframe — look for the demo's raster writes in a
   trace: targets `$FF8240` (palette), `$FF8205/07/09`, `$FF820F` (stride), `$FF8260`).
2. The owner's own words say the flag is *"half displayed"*: the signature of a
   per-scanline palette split or a stride left half-applied — a trace hunt for its
   palette (`$FF8240`) and counter (`$FF8205/07/09`) stores in the section's code is
   the direct test; compare the two machines' RAM banks decoded group-interleaved with
   the section's own palette (the-st `--picture-at` and `--ram-at F`; Hatari
   `savebin` at the matched hit).
3. If it is a machine rule, the witness belongs in `check-counters` (counter store,
   stride) or `check-beam` (palette/scanline timing), the design sentence in
   `design/system-control-unit.md` §9 or `design/beam-raster.md` §4.5, and the fold
   pair measured before and after.

**Ruled out already (do not re-derive)**: the #452 crash at 9 456 / parked halt at
`$31A`; the #467 answer rule up to hit 5; audio (#450/#451); the ball-section base
reload (`2188e418`); the STE counter-store rule (#524); the base-latch rule (#534).

## 3. The bar to reproduce

- Replay to 11 000 (Release): `pc=002014`, 155 166 054 instructions,
  `machineTime=7 051 264 000`, `$21634` ring 550 hits (frames 7 569–8 118).
- Replay to 14 001: `pc=00000b`, 194 530 171 instructions, `machineTime=8 974 977 024`.
- Replay to 20 001: `pc=026e60`, 281 590 268 instructions, `machineTime=12 821 121 024`;
  `--picture-at 19000` shows the corridor (walls, floor, per-line ramp).
- Folds: colour `90dd15a9…`/`d9c67e7d…` (desktop 1121), mono `f51dbedf…`/`fd8dcfd0…`
  (desktop 891) — a moved pair is the owner's blessing.
- `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` PASS on the clean
  committed tree (run both: `validate.sh` alone is not the fold gate — the folds and
  the corpus live in `cpu-shape-check.sh`), and quote the stamp with its commit.

## 4. What a machine change costs

A `src/TheST.Machine` change can move a fold (boot `--frames 1400` Debug, both tubes)
and the `check-scu-trace`/`check-mfp-trace` boot chains; measure the pair and both
chains before asking, and never land a moved pair without the owner's word. Harness
benches write the base latches **before** the machine runs (the field's reload reads
them): a bench that stores `$FF8201/03/0D` mid-field sees it only at the next wrap
(`CounterChecks.Bench`, `CheckBeam.Bench.Setup`, `IoPollChecks`, `RegisterChecks`,
`IoWidthChecks`, `VideoOracleChecks` were all re-based in `#534`).

## 5. Traps

1. **The `$0c3062` hit drifts from the demo frame** (~60 by the late section): anchor
   on demo state and quote both machines' values.
2. **The bank layout is group-interleaved** (20 groups × 4 plane words per 256-byte
   row); a planar decode reads as grey bars in both machines.
3. **Hatari `screenshot` collapses a per-scanline palette** and the-st PPM is a 3-bit
   cube; compare pixel indices through the RAM banks or geometry.
4. **The probe's `frame` boundary is the END of the slab** (`Engine.Run(frame ×
   641 024)`): tick 0 of slab `F` is model line 106.12 of the field in flight
   (display line 43.12); `--ram-at F` dumps mid-draw.
5. **The demo's loop ends in `STOP #$2300`**; the `$0c3062` handler resumes it at
   `$255C6`. The handler entry is HBL 0 / cycle ~136 — it is not a frame job.
6. **A `:once` Hatari breakpoint fires at the first execution after arming** — arm the
   next marker from the current file; heavy work in a marker file (`savebin` 128 KiB)
   kills the open control socket: send the gate, close the socket, let the chain live
   in Hatari's files (`hatari-b2.py`, `hatari-frame-timeline3.py`).
7. **Hatari is realtime only**: `--fast-forward` loops the AMEN starfield; hex needs
   `0x`/`$`; the control socket wants `hatari-debug`/`hatari-option` prefixes;
   `--picture-at` frames beyond `--frames` are silently absent; `--no-digest` leaves
   `sha16` as `-`.
8. **A Debug probe is ~6× slower** than Release — never replay in Debug.

## 6. Reading list

- `docs/handoffs/the-st-492-after-the-base-latches.md` — the base-latch rule, its
  witness, the benches re-based, the bank-layout evidence (this sitting's record).
- `docs/handoffs/the-st-492-after-the-counter-store.md` — the counter-store rule and
  the late section's frame timeline on both machines.
- `docs/handoffs/the-st-492-after-the-late-3d.md` — the anchored comparison table and
  the section descriptions; `the-st-492-after-the-frame-base.md` — the ball section.
- `the-st-machine-debugging` — SKILL.md, `references/braindamage-map.md`,
  `references/tools.md`, `references/process.md`.
- `research/gstmcu-silicon-implementation.md` §5.3, §5.5 (FRAME, the base latches).
- Hatari source: `/opt/data/the-st/hatari/src/video.c` —
  `Video_ScreenCounter_WriteByte`/`ReadByte`, `Video_ScreenBase_WriteByte`,
  `Video_RestartVideoCounter`.
- `design/system-control-unit.md` §9, `design/beam-raster.md` §4.5,
  `design/blitter.md` §5–§6, `design/machine-debugging.md`,
  `design/emulator-limitations.md`.
