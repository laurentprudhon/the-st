# #492 — braindamage after the 3D part: the late 3D section's raster routine (brief, second sitting)

> **Rewritten 2026-12-22, after the second sitting**, on `origin/main` `a3d5cb4e` (the
> ball-section landing merged; record `docs/handoffs/the-st-492-after-the-late-3d.md`).
> The owner's sentence (sitting round 3, verbatim): *"on the braindamage demo, several
> sections of the demo don't work properly after the 3D part : the white and blue
> floating flag is half displayed for example, some screens are completely broken, a late
> 3D part is not displaying properly. I think you would compare screens of an hatari
> execution with this machine execution after the last point you compared until now"*
>
> **Load `the-st-machine-debugging` first** — and its `references/braindamage-map.md`,
> `references/tools.md`, `references/process.md`. `the-st-handoffs` governs the landing.
>
> Landed so far: the ball section 8488–8987 (fix `2188e418`: the video base is sampled at
> the frame reload, not per line; `check-beam` witness 12; folds unmoved) and the
> anchored-VBL comparison of the later sections (record
> `the-st-492-after-the-late-3d.md`: the anchor mapping, the section table, the late
> section's raster routine, the reverted counter-store experiment). The program below is
> what is left.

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

Expected readings (re-taken on `a3d5cb4e`, 2026-12-22):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          83 ok
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
```

(`check-fdc` was 80 at `c068f707`; `a82ad7e1` (#493) added 3 rows. `check-probe` ~25 s;
the others are seconds; a count that is off is a stale harness binary — rebuild
`tools/validation-harness/validation-harness.csproj`, not the model.)

## 1. What the tree hands you (measured on `a3d5cb4e`)

**The anchor.** The demo anchor is the `$0c3062` VBL-handler hit, **never** Hatari's
frame/VBL number: `e VBL` at hit 12 784 read **19 019** (Hatari had 6 235 VBLs before
the demo's handler first ran; the-st's `$0c3062` ring first fires at frame 6 217).
the-st frame = hit + 6 216, verified at hit 2 284 ↔ frame 8 500 by RAM. The replay to
21 000 (`digests`): `pc=029db2`, 286 230 268 instructions, `machineTime=13 461 504 000`,
14 784 `$0c3062` hits = one per field from frame 6 217 to 21 000. Hatari ladder:
`scripts/hatari-oracle.py`'s disk dance with `b pc=$0c3062 :N :once :trace :file cmds`
(screenshot + optional `savebin … $0 $100000`), realtime (~7 min to hit 14 284).

**The anchored comparison (section table, pictures in `/opt/data/cache/scratch-492/`):**

| the-st frame | Hatari hit | verdict |
|---|---|---|
| 11 100 / 11 400 / 11 700 | 4 884 / 5 184 / 5 484 | terrain: shape and colour differ |
| 12 100 | 5 884 | "Call Necronomicon" — **match** |
| 12 400 / 12 800 / 13 200 | 6 184 / 6 584 / 6 984 | cloth flag: wave phase and palette differ |
| 13 600 / 14 000 / 14 500 | 7 384 / 7 784 / 8 284 | same shape, palette differs (14 500 same) |
| 15 000 / 15 500 | 8 784 / 9 284 | section timeline differs (matrix text vs outlines / icosahedron) |
| 16 000 / 16 500 / 17 000 | 9 784 / 10 284 / 10 784 | same shape; 17 000 **matches** |
| 17 500 | 11 284 | section timeline differs ("Lancelot Owl" vs "GRAPHICS") |
| 18 000 | 11 784 | cube: same shape |
| 18 200–20 000 | 11 984–13 784 | **the late 3D corridor: wrong picture (fragments + grey band)** |
| 20 500 | 14 284 | "AMEN." — **match** |

Colour-only differences are not evidence: the PPM's 3-bit cube clips bit 3, and Hatari
`screenshot` cannot show a per-scanline palette at all (its BMP at hit 12 784 holds
greys absent from the `$2F760` ramp both machines share in RAM) — compare geometry.

**The late 3D section (18 167–20 025), measured:**
- At frame 19 000 vs Hatari hit 12 784: non-screen RAM **0** bytes differing (the
  section's RAM is static across Hatari fields 12 760–12 788 — RAM pins nothing here;
  the hit is the anchor). Guest state agrees ⇒ presentation side (suspect 1).
- Low-res, `$FF820F = $30` ⇒ 256-byte line stride. Base alternates `$090000`/`$080000`
  per field at line ~309 (`eori.w #1,($25858)` + `move.w (a1),$FF8200` at
  `$255CA`/`$255CE`), drawing into the flipped bank.
- Per field: wait `$FF8207 == $75` at `$20B02`; 82 per-scanline palette blocks
  `$20B4E…$25596` (ramp at `$2F6C0 + $A0 = $2F760`, one block per HBL — Hatari
  `HBL 181/182…` at `LineCycles 76`); **23 `subq.b #1,($FF8207)` inside the display**
  (display lines ~108–130, one per line; opcode `5311` in the trace); an XOR blit
  (`$25598`: src bank+6 → dst bank+`$106`, X 20, Y 117, X inc 8, Y inc `$68`, HOP 2,
  LOP 6, BUSY|HOG); the span renderer (`$25A40`/`$26B00`/`$26E00`) and the fill lists
  (`$20300…$209FE`).
- Counter READ agrees: Hatari exits the `$FF8207 == $75` wait at `HBL 179`,
  `LineCycles 408`, `$FF8205/07/09 = $09/$75/$00` (`$097500`); the-st trace exits at
  field line 180.8 (display line 117.8).
- Counter STORE differs: `WriteVideoCounter` re-anchors the line at once
  (`_vaLineStart = written − 2·words`) and the next line's
  `_vaLineStart = _frameVaBase + _fieldVaOffset` drops it. Hatari
  (`Video_ScreenCounter_WriteByte`) delays a store made inside the display (or right
  border) to the end of the line (`VideoCounterDelayedOffset` applied at
  `Video_CopyScreenLineColor`'s close), keeps the shift across lines (counter reloaded
  from the base only at the frame, HBL 310), and a read answers the delayed value
  (`Video_ScreenCounter_ReadByte`).
- A reverted experiment (deferred store + persistence + delayed read) kept
  `check-counters` 14, `check-beam` 36, `check-picture` 23, `check-io-widths` 75 ok and
  moved the frame-19 000 picture from a uniform grey band to the per-line ramp gradient
  — but the corridor polygons still were not in the displayed bank: at the frame-19 000
  boundary the displayed bank `$090008` held sparse fragments while `$080008` held the
  drawn corridor (the renderer finishes at line ~105; the probe boundary is field line
  ~96, so a boundary dump sees the drawing mid-flight).

## 2. The asks, in order

**A. The STE video-counter store rule (machine).** In `SystemControlUnit.Raster.cs`: a
store to `$FF8205/07/09` before the line's fetch window opens (or on a blanking line)
moves the counter at once and persists; inside the display (or the right border) it is
delayed to the line close, applied to the next line's start, persists across lines until
the frame reload (reset `_fieldVaOffset` on wrap), and `VideoAddressAt` answers the
delayed value. Witnesses: `check-counters` `TheCounterWrites` bench — add a row that
stores mid-window, asserts the current line's counter is unchanged, the next line's
start is shifted, the shift persists on the following line, and the read answers the
delayed value; the existing pre-window row (`writeAt = lineStart3 + 100`, before the
first word at cycle 44) and the `IoPollChecks` video-beam row (stores after the window,
read-back `$00/$76`) must stay green. Then re-run the anchored compare at 18 400–20 000.

**B. Why the drawn bank is not the displayed bank (machine or timing).** After A (or
independently): a `ReplayProbe` harness printing at the frame boundary
`HeldAt($FF8201/03/0D/0F)`, `VideoBase`, `VideoAddressAt`, and a descriptor of both
64 KB banks (`$080000`, `$090000` at stride 256, 16-colour palette `$20026`); compare
with Hatari `m w 0xff8205-0xff8209` at the same hit. Decide whether the fills target the
flipped bank (`[0x25858]` high word), whether the flip is a field early/late, or whether
the drawing loses the beam race.

**C. Terrain (11 100–11 700) and flag (12 400–13 200).** Same anchored compare; first
compare RAM at the anchor (`--ram-at F` against Hatari's per-hit `savebin`) to split
"wrong state" from "wrong picture"; then check whether these sections also read/write
the video counter or split the palette per line (trace hunt for `8207`/`8240` writes in
the section's code).

**D. Section timeline (15 000–15 500, 17 500).** Find the demo's own section/frame
counter in RAM and compare it at the same hit in both machines before calling it a
machine defect.

**Ruled out already (do not re-derive)**: the #452 crash at 9 456 / parked halt at
`$31A`; the #467 answer rule up to hit 5; audio (#450/#451); the ball section base
reload (#492 slice 1).

## 3. The bar to reproduce

- Replay to 11 000 (`--frames-csv`, digests): `pc=002014`, 155 166 054 instructions,
  `machineTime=7 051 264 000`, `$21634` ring 550 hits (frames 7 569–8 118).
- Replay to 21 000: `pc=029db2`, 286 230 268 instructions, `machineTime=13 461 504 000`.
- The anchored comparison table of §1 reproduced on the tree under test.
- `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` PASS on the clean
  committed tree; folds (`EXPECT_DIGEST`/`EXPECT_STREAM`, colour and mono) quoted
  before any ask.

## 4. What the fix costs in pair terms

A `src/TheST.Machine` change moves the pair only if the boot's VBL hook samples the
counter/base (`check-mfp-trace` `boot-mfp-wakes`, `check-scu-trace` `boot-scu-wakes`
goldens may move with an interrupt-path change). Measure `boot --frames 1400` Debug on
both tubes before the ask; a moved pair is the owner's blessing (`the-st-handoffs`).

## 5. Traps

1. **Anchor on the `$0c3062` hit, never Hatari's frame/VBL number** (`e VBL` at hit
   12 784 read 19 019).
2. **Hatari `screenshot` cannot show a per-scanline palette** (greys absent from the
   `$2F760` ramp in its BMP at hit 12 784). Compare geometry; colours from the-st's tube
   picture only, with the 3-bit-cube caveat.
3. **A frame-boundary RAM dump catches the late renderer mid-draw** (finishes at ~line
   105; boundary at field line ~96).
4. **Absolute frame numbers are this tree's** — quote hit and frame (hit + 6 216).
5. `--no-digest` leaves `sha16` as `-`: `trace-diff --frames-csv`'s lag scan needs the
   digests.
6. `--picture-at` frames beyond `--frames` are silently absent.
7. **Hatari is realtime only**: `--fast-forward` loops the AMEN starfield; screenshots
   `.bmp` only; the control socket wants `hatari-debug`/`hatari-option` prefixes; hex
   needs `0x`/`$`; a `b pc=$P :H :trace :file f` on a per-field routine fires once per
   field — gate it from a hit's `:file`.
8. **A Debug probe is ~6× slower** than Release — never replay in Debug.

## 6. Reading list

- `docs/handoffs/the-st-492-after-the-late-3d.md` — this sitting's record: the anchored
  table, the late section's mechanism, the counter-store experiment, the scratch
  instruments.
- `docs/handoffs/the-st-492-after-the-frame-base.md` — the ball-section record.
- `the-st-machine-debugging` — SKILL.md, `references/braindamage-map.md` (demo map, the
  #492 law), `references/tools.md`, `references/process.md`.
- Hatari source: `/opt/data/the-st/hatari/src/video.c` —
  `Video_ScreenCounter_WriteByte`/`ReadByte` (delayed offset),
  `Video_RestartVideoCounter` (base reload at HBL 310).
- `design/system-control-unit.md` §9 (the counter rule), `design/beam-raster.md` §8.2,
  `design/blitter.md` §5–§6, `design/machine-debugging.md`,
  `design/emulator-limitations.md`.
