# #492 — braindamage after the 3D part: the later sections at an anchored VBL compare (record)

Written 2026-12-22 on branch `492-braindamage-after-3d` at `a3d5cb4e` (`origin/main`; the
tree is the merged ball-section landing — this sitting's commits are docs only). Brief:
`docs/handoffs/the-st-492-braindamage-after-3d.md`.

**The ticket is not done.** The later sections from frame 8 000 on were compared with
Hatari at anchored VBLs for the first time: four sections match, three differ, and the
late 3D corridor section (frames 18 167–20 025, the owner's "late 3D part") is
systematically wrong — a torn picture with stray wireframe fragments and a grey band where
Hatari shows the polygon corridor. The guest state agrees with Hatari to the byte
(non-screen RAM: 0 bytes differing at frame 19 000), so the defect is in the presentation
and/or the beam-timed drawing, not in what the demo has computed. The section's raster
routine — a per-scanline palette split plus 23 mid-display stores to the STE video
counter `$FF8207` — reads the counter at the same raster line in both machines; the model's
rule for a counter *store* inside the active display differs from the silicon's (and
Hatari's). A one-file experiment (reverted, not landed) shows that fixing the counter-store
rule changes the displayed picture from a uniform grey band to the intended per-line ramp
gradient, but the corridor polygons still do not reach the displayed buffer — a second
question (which double-buffer bank the fills target against the bank the base flip
presents) stays open.

## Readings taken on the tree

- Builds: `TheST.sln` Debug and Release, 0 warnings / 0 errors; `analysis-cli` Release.
- Quick readings (Debug harness, `TMPDIR=/opt/data/cache/scratch-492`):
  `check-probe` 42 ok, `check-trace-diff` 18 ok, **`check-fdc` 83 ok** (the brief's
  80 was taken at `c068f707`; `a82ad7e1`, #493, added rows to `CheckFdc.cs`),
  `check-phases` 14 ok, `check-bus` 24 ok, `check-reset` 25 ok,
  `check-host-reset` 23 ok.
- Replay to 11 000 (`--frames-csv`, digests): `pc=002014`, 155 166 054 instructions,
  `machineTime=7 051 264 000` — identical to the record's post-fix run; call-ring
  `$21634` hits 550 (frames 7 569–8 118).
- Replay to 21 000 (`--frames-csv`, `$0c3062` ring): `pc=029db2`, 286 230 268
  instructions, `machineTime=13 461 504 000`, 14 784 `$0c3062` hits = one per field
  from frame 6 217 to 21 000 (there are none before frame 6 217).
- Replay to 19 002 with a 3-frame trace (18 999–19 001) and `--ram-at 19000`:
  `pc=026d4a`, 266 577 263 instructions, 44 910 trace lines (14 963–14 983 a frame).

## The frames.csv scan (7 734 → 21 000, digests)

The first slice's replay to 11 000 was re-taken (`--picture-at 7734…11000`); a second
replay to 21 000 added pictures every 25 frames in 18 400–20 600. Held screens (one
digest for n ≥ 2 frames) — the long ones are the demo's static title cards, not a hang:

| frames | n | what |
|---|---|---|
| 8 104–8 119 | 16 | end of 3D part (hold + black) |
| 8 168–8 184 | 17 | black between 3D and ball |
| 8 481–8 486 | 6 | ball section transition |
| 8 981–8 993 | 13 | ball section close + black |
| 9 503–9 515 / 9 545–9 700 | 13 / 156 | black, then the "Call Necronomicon" card |
| 10 231–10 238 / 10 714–10 746 / 10 795–10 912 | 8 / 33 / 118 | black + held screens |
| 11 720–11 750 / 11 780–12 148 | 31 / 369 | black, then "Call Necronomicon" |
| 12 196–12 248 | 53 | held |
| 14 997–15 703 | 707 | matrix text |
| 15 819–16 736 | 918 | yellow insect |
| 16 812–16 864 / 17 254–17 306 / 17 535–17 586 | 53 each | held screens |
| 18 153–18 166 | 14 | black before the late 3D section |
| 20 249–20 276 | 28 | AMEN transition (pairs), AMEN stable from 20 277 |

A lag-4 repeat (`sha16` equal to four frames earlier) occurs only inside those static
holds, in the two-frame holds of the fade pairs (12 149–12 176, 13 015–13 029,
14 931–14 953, 17 191–17 195…) and in the alternation pairs of the late section
(18 609–18 633, 19 447–19 481, 19 659–19 687, 19 778–19 793). The #452 lag-4 flicker
signature (a digest repeating from four frames earlier in an animated section) does not
recur.

## Anchored Hatari comparison (frames 8 000 → 21 000)

Anchor: Hatari `b pc=$0c3062 :N :once :file cmds`; the-st frame = N + 6 216 (verified at
hit 2 284 ↔ frame 8 500, the ball-section witness: RAM agrees to 39 stack bytes; the-st's
own `$0c3062` ring is one hit per field from frame 6 217). Hatari is a different
*machine* field number (its `e VBL` at hit 12 784 reads 19 019) — the **hit number** is
the demo anchor. Active area: the-st tube face crop (112,152)–(752,636) of the 1024 × 758
picture, Hatari BMP crop (96,60)–(736,458) scaled to 320 × 199; pictures in
`/opt/data/cache/scratch-492/{replay21,hatari-mid,hatari-late2}` (scratch, not kept).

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
| 18 200–20 000 | 11 984–13 784 | fragments + uniform grey band | 3D corridor (perspective grey walls, yellow floor) | **differs: the late 3D section** |
| 20 500 | 14 284 | "AMEN." | "AMEN." | **match** |

The colour-only differences are not evidence: the PPM's 3-bit cube clips the STE
palette's bit 3 (`the-st-492-after-the-frame-base.md` trap 2), and Hatari's `screenshot`
does not reproduce per-scanline palette changes at all (trap 2 below). The shape
differences at 11 100–11 700 and 12 400–13 200 and the section-timeline differences at
15 000–15 500 / 17 500 are real and are left for the next sitting.

## The late 3D section (frames 18 167–20 025)

- **State against picture.** The-st RAM at frame 19 000 (`--ram-at 19000`) against
  Hatari at hit 12 784: `other` **0** bytes differing, `graphics` 25 107, `dma-sound` 208,
  `stack` 39. Hatari's non-screen RAM does not move across 12 760–12 788 (only graphics
  13 457 and stack 8 change), so RAM pins nothing in this window; the anchor is the hit
  number. The guest's computed state agrees; the display does not ⇒ suspect 1
  (§3.1) answers **wrong picture with the right state** — the painting side.
- **What the section is.** Low-res (`$FF8260 = 0`), line stride 256 bytes
  (`$FF820F = $30`, `LineWidthBytes = 160 + 2×48`), base alternating `$090000` /
  `$080000` each field: `eori.w #1,($25858)` + `move.w (a1),$FF8200` at `$255CA`/`$255CE`
  (line ~309, the bottom border), drawing into the flipped bank. Per field the frame
  job is: a wait for `$FF8207 == $75` (`$20B02: cmp.b (a1),d0; bne`), then 82
  per-scanline palette blocks `$20B4E…$25596` (one per HBL; `move.w dX,$FF8240` and 7
  words to `$FF8242…$FF824E`; 82 words of ramp read from `$2F6C0 + $A0 = $2F760`),
  23 `subq.b #1,($FF8207)` stores inside the active display (one per line, display
  lines ~108–130: trace clocks 133 960 → 139 064), then an XOR blit
  (`$25598…`: source bank+6 → destination bank+`$106`, X 20, Y 117, X inc 8, Y inc `$68`,
  HOP 2, LOP 6, BUSY|HOG — the CPU stalls to tick 211.9), then the span renderer and
  the blit fill lists (`$20300…$209FE`, the `movem` register lists).
- **The counter read agrees.** Both machines' routine leaves the `$FF8207 == $75` wheel
  at display line ~117: Hatari (hit 12 784, `--ram` probe) `HBL 179`,
  `LineCycles 408`, `e VBL 19019`, counter registers `$FF8205/07/09 = $09/$75/$00`
  (`$097500` at `0x90000 + 117 × 256`); the-st trace wait exit at tick 151 368
  (field line 180.8 = display line 117.8, VBL handler at tick 211.9 = field line 5).
  The per-scanline palette blocks run one per line in both (Hatari `HBL 181/182…` at
  `LineCycles 76`; the-st `move.w d1,$FF8240` at probe ticks 153 536, 154 608, …).
- **The counter store differs.** The model's `WriteVideoCounter` re-anchors the line's
  start at once (`_vaLineStart = written − 2·words`) and the next line recomputes
  `_vaLineStart = _frameVaBase + _fieldVaOffset`, which drops the store; a store inside
  the display moves the rest of the current line. Hatari (`Video_ScreenCounter_WriteByte`)
  delays a store made inside the display (or in the right border) to the end of the line
  (`VideoCounterDelayedOffset`, applied at `Video_CopyScreenLineColor`'s close), the
  counter is reloaded from the base registers only at the frame (HBL 310), and a read
  answers the delayed value (`Video_ScreenCounter_ReadByte`). This is the deviation the
  first record's trap 3 named ("no section measured here writes the counter").
- **Experiment (reverted).** A local change to `SystemControlUnit.Raster.cs` (deferred
  store inside the display folded into `_fieldVaOffset` at line close, persisted; read
  answers the delayed value; immediate before the window and on blanking lines) left
  every chip check green (`check-counters` 14 ok, `check-beam` 36 ok, `check-picture`
  23 ok, `check-io-widths` 75 ok — no existing row pins the immediate mid-line re-anchor)
  and moved the frame-19 000 picture from a uniform grey band to the per-line ramp
  gradient the blocks write — but the corridor polygons still did not appear in the
  displayed bank: the drawn corridor sits in the *other* bank (decode of
  `ram-19000.bin`: base `$090008` sparse blue + fragments, the displayed picture;
  `$080008` the full corridor image with the 16-colour palette at `$20026`). So the
  store rule is part of the answer and the buffer-bank question is another part. The
  change was reverted (`git checkout -- src/TheST.Machine`); no machine change lands in
  this docs commit.

## Traps that turned out real

1. **The demo anchor is the `$0c3062` hit, never Hatari's frame/VBL number.** `e VBL`
   at hit 12 784 read 19 019 — Hatari had 6 235 VBL interrupts before the demo's
   handler executed for the first time (the-st's handler first runs at frame 6 217).
   Labelling a Hatari screenshot `hit + 6216` in Hatari's own frame terms is a 19-field
   error by frame 19 000.
2. **Hatari `screenshot` cannot show a per-scanline palette.** The BMP at hit 12 784
   holds three colours — `(0,0,51)`, `(119,119,153)`, `(85,85,119)` — none in the
   `$2F760` ramp both machines share in RAM. Its colours for a split-screen section are
   the palette current at capture, not what the beam painted; compare geometry, and
   take colours from the-st's tube picture (with the 3-bit-cube caveat) only.
3. **A frame-boundary RAM dump catches the drawing mid-flight.** The late section's
   renderer finishes at line ~105 of the field it displays and the probe boundary is
   field line ~96, so the drawn bank read at the boundary can be ~90 % drawn — a sparse
   bank at the boundary is not proof of a failed draw.
4. **`--picture-at` frames beyond `--frames` produce no file** (silent) — a comparison
   sheet keyed on missing pictures reports "no picture".

## What is left

1. **The STE video-counter store rule** (`$FF8205/07/09`): a store inside the active
   display is delayed to the end of the line and the shift persists across lines until
   the frame reload; a read answers the delayed value. Unit rows belong in
   `check-counters` (the `TheCounterWrites` bench: mid-display store invisible mid-line,
   next line shifted, persists, read-back delayed; the existing pre-window row stays);
   the `check-beam` witness 12 (base reload) must stay green. Measure the folds after:
   this may leave `run.digest`/`run.stream` unmoved (it moves no timing, only an address
   the boot's VBL hook may sample) — measure, do not forecast.
2. **Why the drawn bank is not the displayed bank in the late section** (frames
   18 167–20 025): the flip at line ~309 and the fills' target bank (`[0x25858]`
   high word), or the drawing racing the beam. First step: a stateprobe (`ReplayProbe`
   + `Machine.SystemControlUnit.HeldAt`) printing `$FF8201/$FF8203/$FF820D/$FF820F`,
   `VideoBase` and `VideoAddressAt` at the frame boundary plus the two banks' content
   descriptors, against Hatari's `m w 0xff8205-0xff8209` at the same hit.
3. The same anchored comparison at 11 100–11 700 (terrain) and 12 400–13 200 (flag):
   shape/phase differ while the state section holds — check whether these are the same
   beam-timed-family mechanisms (counter/palette) or a separate draw difference.
4. The section-timeline mismatches at 15 000–15 500 and 17 500 (the-st shows the
   matrix text / "Lancelot Owl" where Hatari shows outlines + icosahedron / "GRAPHICS"):
   likely a drift in the demo's section clock between the machines; measure the demo's
   own frame counter in RAM at the same hit before filing.

## Instruments and scratch

`/opt/data/cache/scratch-492/` (scratch, not kept): `replay/` (to 11 000),
`replay21/` (to 21 000, pictures 18 400–20 600 every 25), `replay19000/` (trace
18 999–19 001, `ram-19000.bin`), `hatari-mid/` (17 anchored shots + RAM at 4 884,
8 784, 11 784), `hatari-late2/` (20 shots 11 884–14 284 + RAM at 12 384/12 784/12 984),
`hatari-timing2/` (HBL / LineCycles / counter registers at the palette routine),
`cmp-mid-*.png`, `cmp-12400.png`, `late-sheet.png`, `fix1/` (reverted experiment),
`stateprobe/` (a `ReplayProbe` harness printing SCU registers per frame boundary).
`hatari-late-timing.py` (scratch driver: a breakpoint at a hit whose `:file` arms the
routine's PCs) is the template for the next timing probe.
