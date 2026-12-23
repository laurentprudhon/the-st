# #492 — braindamage after the 3D part: the base latches are read only at the `FRAME` pulse (record)

Written 2026-12-23 on branch `492-braindamage-after-3d` at `ec4ea3c4` (the merge of #524)
plus this sitting's commits. Brief: `docs/handoffs/the-st-492-braindamage-after-3d.md`
(rewritten again below). Previous record: `docs/handoffs/the-st-492-after-the-counter-store.md`.

**This sitting landed ask B — the late 3D section's picture.** The section is a beam-race
by design and its banks were fine; the defect was the **video base reload**: the model
re-sampled `$FF8201`/`$FF8203`/`$FF820D` at every line the beam was outside the active
display (`if (!_v)` in `BeginRasterLine`), so the demo's flip at line 5.8 switched the
display base *within the same field* — the beam scanned the bank the frame job was
erasing and redrawing. The base latches are read only at the `FRAME` pulse (the field's
wrap), so the flip lands on the next field and the beam reads the bank the previous
field completed: the corridor's filled walls and the gradient floor band now show at
18 500–20 000, and the terrain/flag frames (11 100–13 200) are byte-identical.

## 1. The rule, in the design's own terms

`research/gstmcu-silicon-implementation.md` §5.3: "`FRAME` (sheet 20, feeding sheets 11
and 15) is the pulse that tells the video address counter to reload"; §5.5 step 4: the
base registers' write nets (`WVIDBH*`…) are read by "the video address counter's reload
path, gated by `FRAME` — so the value written is invisible until the next frame
boundary". One reader, one gate. There is no second, per-line reader and no
"immediate during the border" path.

`src/TheST.Machine/Chips/SystemControlUnit.Raster.cs`:

- `BeginRasterLine` no longer samples `VideoBase` (the `if (!_v) _frameVaBase = VideoBase
  & 0xFFFFFE;` block is gone); `_vaLineStart = _frameVaBase + _fieldVaOffset` stands on
  what `EndRasterLine`'s wrap block loaded.
- `EndRasterLine`'s wrap block is the `FRAME` pulse of the model: it reloads
  `_frameVaBase = VideoBase & 0xFFFFFE`, zeroes `_fieldVaOffset` and `_vaPendingDelta`.
- `SystemControlUnit.cs` `Launch()` opens the field with the same reload, so the first
  field counts from whatever the latches hold when the machine starts (a bench or a
  guest that wrote them before running gets them; a store inside the field waits for
  the wrap).
- Design: `design/system-control-unit.md` §9 (the parenthetical rewritten: latches,
  `FRAME` pulse, witness row) and `design/beam-raster.md` §4.5.

Witness: new `check-counters` row `TheVideoBaseLatches` (2 assertions): writing
`$FF8201/03/0D = $030000` at line 5 leaves the field's counter on the reloaded base
(`$067840 + 2 lines` at line 65), and the next field's wrap reads the latches
(`$030000 + 2 lines`). `check-counters` 15 → 17 ok.

## 2. Harness benches that had leaned on the border sampling

With the rule strict, the benches that wrote the base at instant 0–5 of the first field
and expected it live at line 63 lost their screen (5 + 10 + 2 rows failed). They were
re-based to write the latches before the reload:

- `CounterChecks.Bench` launches the chip at the first `RunTo` (the base a row writes
  before it is the reload value) — `TheVideoReload`, `TheVideoRate` and the rest.
- `CheckBeam.Bench.Setup` and row 8 (`HiddenFourHundredLineColour`) write the base
  before the machine runs.
- `IoPollChecks` video-poll row: the whole timeline sits one 60 Hz field (263 × 2 032 =
  534 416 ticks) later, because a base store during the first field is invisible until
  the second.
- `CheckView` already wrote its latches before `Launch()` — it passes unchanged.
- And three bus-level rows wrote the base after launch and read in the same field:
  `RegisterChecks`' counter-triple row (`$FF8205/07/09` read in the field after the stores),
  `IoWidthChecks`' video-counter pair and `VideoOracleChecks`' `scn.linewidth.stride`
  (the sample line sits one field later).

Measured after: `check-counters` 17, `check-beam` 36, `check-picture` 23, `check-video`
32, `check-view` 96, `check-palette` 13, `check-probe` 42, `check-io-polls` 66,
`check-scu-trace` 9, `check-mfp-trace` 9, `check-phases` 14, `check-bus` 24,
`check-reset` 25, `check-fdc` 83 — all 0 FAIL.

## 3. What the late section does now (measured)

- Replay to 20 001, `--picture-at 18400…20000` (Release): the corridor appears —
  18 800 partial, 19 000 full corridor with yellow/lavender walls and the cyan-violet-
  orange floor gradient band, 19 500 / 19 800 / 20 000 likewise; before the change the
  same frames were dark blue + sparse wireframe spans + the ramp bands only.
- Replay to 14 001 with 11 100, 11 400, 11 700, 11 800, 12 400, 12 800, 13 200: **0
  pixels differ** from the pre-change run; only the late section moved.
- Folds unmoved: colour `90dd15a9…` / stream `d9c67e7d…`; mono `f51dbedf…` /
  stream `fd8dcfd0…` (Debug `boot --frames 1400`, both tubes, desktop 1121 / 891).

## 4. Evidence collected on the way (keep it — the next sitting will want it)

- **Bank layout is group-interleaved**, not planar: 20 groups of 4 plane words per
  256-byte row (`row + 2*(4*g + plane)`). Decoded with a planar layout the banks read
  as grey vertical bars in *both* machines — an artefact that cost the third sitting a
  false lead. With the right layout the the-st bank and the tube picture agree exactly.
- **the-st late section** (`ReplayProbe`, frames 19000 + line offsets, Release):
  `$25858` long = `$00090000`/`$00080000` toggled by the flip at model line 5.8
  (`eori.w #1` + `move.w (a1),$FF8200`); the frame job draws into
  `a6 = long($25858) + $63A0` — the same bank the flip selects; `$2F6BE = $FF` (the
  full-draw path); the XOR blit (`$25598`, src bank+6 → dst bank+`$106`, X 20, Y 117,
  X inc 8, Y inc `$68`, LOP 6) turns the wireframe bank into the corridor two fields'
  worth of loop later. Before the fix: tick 0 (line 106) `$090000` had 107 index-10
  pixels against 15 529 in `$080000`; tick 219 (line 12, after the flip) showed the
  counter already at `$080000` — the flip's base in the same field.
- **Hatari** (`hatari-b2.py`, chain flip `$255CE` → wait `$20B02` → xor `$25598` →
  end `$255D8` → flip3 → wait2): hit 11900 fires 144 fields before the section loop
  starts (banks still empty); `video.c` `Video_ScreenBase_WriteByte` only latches the
  register, `Video_RestartVideoCounter` reloads at HBL 310 (50 Hz) / 260 (60 Hz) — the
  same rule the silicon study gives, reached from the other side.
- **Frame timeline** (from the third sitting's records): the-st model lines flip 5.8,
  job 5.9–94, spans to 115.5, wait-loop exit 180.2, palette blocks 180.2–262.9, XOR
  blit 262.9–5.0; Hatari HBL 5 flip, wait entry 126, subq1 180, palette 181, xor 262
  (display line = HBL − 62).

## 5. Traps

1. **Model line at a probe boundary**: tick 0 of `ReplayProbe`'s slab `F` is model line
   106.12 of the field in flight (display line 43.12); the vertical table's active
   window is 63…262. (The earlier note said 96.09 — that was wrong for this section.)
2. **`--ram-at F` dumps at that boundary**, mid-draw; the bank being drawn is the one
   the beam will read two fields later (post-fix) — for a "final" bank, dump a later
   frame or read the other bank.
3. **The counter's high byte follows the flip only because of the bug this sitting
   fixed** — after the fix the counter stays on the old base until the wrap.
4. **Hatari's control socket drops if a breakpoint's command file does heavy work**
   (`savebin` of 128 KiB) while the client stays connected: send the gate, close the
   socket, let the chain live in Hatari's own command files.
5. **PPM colours are a 3-bit cube** — compare pixel indices through the RAM banks, not
   RGB triples, when a per-line palette is in play.

## 6. What is left

- **C** — terrain (11 100–11 700) and flag (12 100 – 13 200) sections were *not*
  touched by this change (0 pixels differ); the second sitting's "shape/colour differ"
  readings there still stand against Hatari and need a state-matched anchor (the bank
  phase or a per-frame RAM cell), not `hit + 6 216`.
- **D** — the timeline rows (15 000–15 500, 17 500) still to re-anchor on demo state.
- The "AMEN." end screen (≈20 500) was reported as matching; re-check it after this
  change on the same probe run.
