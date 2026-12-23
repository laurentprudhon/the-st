# #492 — braindamage after the 3D part: the video-counter store and the late section's frame timeline (record)

Written 2026-12-22/23 on branch `492-braindamage-after-3d` at `4611967b` (`origin/main`
plus this sitting's commits). Brief: `docs/handoffs/the-st-492-braindamage-after-3d.md`
(rewritten again below). Previous record: `docs/handoffs/the-st-492-after-the-late-3d.md`.

**This sitting landed ask A** — the STE video-counter store rule (`$FF8205/07/09`: a
store inside the display is held to the line's close and persists across lines until the
frame's reload, a read answers the delayed value) with its unit row and the two design
paragraphs; folds unmoved (colour `90dd15a9`/`d9c67e7d`, mono `f51dbedf`/`fd8dcfd0`). It
also measured the late section's frame timeline in both machines and found **the anchor
itself drifts**: at the same demo state (the `$0A` screen bank phase) Hatari's
`$0c3062` hit is 11 884 while the-st's is 11 944–11 951 — ~60 handler executions apart.
The corridor view in the two RAM buffers at "hit 12 784 ↔ frame 19 000" therefore is not
the same frame, and the comparison table's "timeline differs" rows (15 000–15 500,
17 500) need re-anchoring on demo state.

## 1. Ask A — the counter store rule (landed)

`src/TheST.Machine/Chips/SystemControlUnit.Raster.cs`:

- `_vaPendingDelta`: a store to `$FF8205/07/09` inside the display (or its right border)
  is remembered as a delta against the line's un-offset counter and applied at
  `EndRasterLine` after the line's own step; before the fetch window opens (or on a
  blanking line) the store moves `_vaLineStart` at once and folds into `_fieldVaOffset`
  so it persists.
- A store now persists across lines until the frame's reload (`_fieldVaOffset` is zeroed
  on wrap only); previously the next line recomputed the start from `_frameVaBase +
  _fieldVaOffset` and dropped the store, and the current line was re-anchored mid-line.
- `VideoAddressAt` adds the pending delta (a read answers the delayed value);
  `_vaPendingDelta` is cleared in `Reset` and on the frame wrap.
- Design: `design/system-control-unit.md` §9 (the rule sentence rewritten) and
  `design/beam-raster.md` §4.5 (one clause).

Witness: new row in `tools/validation-harness/CounterChecks.cs` `TheCounterWrites` —
"a counter store inside the display is held to the line's close: the read answers the
delayed value, the line's fetch carries on, the next line starts shifted and the shift
persists" (stores `$FF8207 = $00` at `deOpen + 32` on the fifth display line, checks the
read, the continuation at `+16`, the next line's start and the line after).

- **Red on the parent**: with `src/TheST.Machine` stashed the new row fails
  (`next line $067B60 (expected $060160)`, the written value dropped) while the other 14
  rows stay green; green after the fix (`15 ok`).
- Checks green: `check-counters` 15, `check-beam` 36, `check-picture` 23,
  `check-io-widths` 75, `check-io-polls` 66, `check-phases` 14, `check-bus` 24,
  `check-reset` 25, `check-scu-trace` 9, `check-mfp-trace` 9.
- Folds (Debug `boot --frames 1400`, both tubes): colour digest `90dd15a9…`, stream
  `d9c67e7d…`, desktop 1121, 68 221.3 pops; mono digest `f51dbedf…`, stream
  `fd8dcfd0…`, desktop 891, 66 575.3 pops — **unmoved** (no blessing asked).
- Gate: `scripts/cpu-shape-check.sh origin/main` → exit 0 (corpus closed on both
  columns, the folds are the blessed pairs, G8 inside the parent's +0.6 ms).
  `scripts/validate.sh` → see the gate stamp in the ticket comment.

### Effect on the screens (anchored compare re-run)

Replay to 20 001 with `--picture-at 11100,11400,11700,12400,12800,13200,18400,…,20000`:

- The terrain/flag pictures at 11 100–13 200 are **byte-identical** to the parent
  (0 pixels differ) — those sections do not touch the counter; asks C/D stand.
- The late section changes on every sampled frame: ~38 % of the active pixels move in
  the bottom 82 lines — the per-line colour ramp the 82 palette blocks write now shows
  (a smooth violet→pink→cyan→… gradient where the parent held one flat grey band). The
  corridor wall fills are still not visible in the sampled displayed frames: at the
  frame-19 000 boundary the displayed bank `$090008` holds the floor band (rows 118–199)
  and wireframe spans, while the other bank `$080008` holds the whole corridor (walls,
  floor, sky); the fills arrive at display line ~31–52 of the field, after the beam.

## 2. The late section's frame timeline, both machines

The-st, from the trace at frames 18 999–19 001 (model lines: the field origin is the
wrap, active 63–262; the trace's tick `p` sits at model line `106.27 + p mod 313`):

| event | line |
|---|---|
| VBL raised (table line 308, tested at cycle 502) | 308.98 |
| CPU stalled by the XOR blit's HOG (12 CPU cycles a word, 2 340 words) | 262.9 → 5.0 |
| `$0c3062` VBL handler entered (pending since 308.98) | 5.04 |
| flip `eori.w #1,($25858)` / base write `move.w (a1),$FF8200` | 5.81 / 5.83 |
| frame job `$2015C`: palette, zero-fill, 13 blit fills, 351 `movem.l` row stores | 5.93 → 94 |
| span renderer `$25A40`/`$26B00` | 94 → 115.5 |
| wait loop `$20B02` (`$FF8207 == $75`) entry → exit | 115.5 → 180.2 |
| 82 palette blocks (`$20B48…$25596`), 1.000 line each | 180.2 → 262.9 |
| 23 `subq.b #1,($FF8207)` at one a line (display lines 117.7–139.7) | 180.7 … |
| XOR blit `$25598` (src bank+6 → dst bank+`$106`, X 20, Y 117, X inc 8, Y inc `$68`, HOP 2 LOP 6) | 262.9 → 5.0 |

Hatari, gate at `$0c3062` hit 12 100, steady frame (VBL 18 336; screen bank `$090000`,
`$FF8205–09` = `$097500` at the palette):

| event | HBL | LineCycles |
|---|---|---|
| flip `$255CA` | 5 | 456 |
| wait entry `$20B02` (drawing finished) | 126 | 232 |
| first `subq` `$20B48` | 180 | 444 |
| first palette write `$20B7C` | 181 | 76 |
| XOR blit `$25598` | 262 | 444 |
| next flip `$255CA` | 5 | 460 |

Display line = HBL − 62 (display line 117 = HBL 179, the wait exit with counter
`$097500`): Hatari's phase matches the-st's within a line from the wait exit through the
XOR blit (180.7, 181, 262, flip 5). The **drawing part** (flip → wait entry) is 120.8
lines in Hatari (finishes at display line ~64) against 109.5 in the-st (display line
~52.5): both machines finish the fills *after* the beam has scanned the top of the
screen — the late section is a beam-race by design, and the-st runs it ~11 lines
*ahead* of Hatari. So "the fills are not in the displayed bank at the field's start" is
not by itself a defect; the picture difference to explain is what the beam sees in
those first lines (and the bank/flip arithmetic).

## 3. The anchor drifts — do not anchor on `hit + 6 216` past frame ~18 000

- At the `$0A` screen-bank phase (a one-time transition before the late section: the-st
  base `$0A0000` at frames 18 160–18 166, then `$09`/`$08` alternating from 18 168) the
  the-st `$0c3062` hit is **11 944–11 951**; in Hatari the same phase sits at **hit
  11 884** (counter `$0A7500`, VBL 18 105 at the gate; flip counter `$0A3A00` at VBL
  18 250). ~60 handler executions apart.
- The fixed offset *was* exact early: hit 2 284 ↔ frame 8 500 (RAM agrees, the ball
  witness); at 15 000 (hit 8 784) the non-screen RAM agrees to 97 cells (mostly
  `$400–$437` plus `$53B8/$6033/$6352…`) — so the drift accrues between 15 000 and
  18 000, not from boot.
- Consequence: the late-section comparisons "hit 12 784 ↔ frame 19 000" compared frames
  ~60 apart (the corridor views in the RAM buffers differ by that much: the-st 19 000
  shows the receding corridor, Hatari's banks show a close-wall view), and the record's
  "section timeline differs" rows (15 000–15 500, 17 500) are suspect — re-anchor them
  on a demo state (the bank phase, the AMEN transition, a RAM cell that moves per frame)
  before calling them defects. At 15 000 the state agrees (97 cells) although the
  screens differ (matrix text vs outlines), so that row is probably a real picture
  difference, not drift.

## 4. What is left (the brief's asks B–D)

- **B** — the late section's picture: with the counter rule in, re-measure at a
  *state-matched* anchor (the bank phase / the flip's counter read, not the hit number)
  and compare what the beam sees in display lines 0–60 on both machines (the-st's field
  at display lines 0–52 shows wireframe + stale content where Hatari shows its drawn
  walls in the test field's lines 0–64). Suspects: which bank the fills target against
  the flipped base at the sampled line, or the XOR blit's partial-word pass over the
  displayed bank. A state-matched probe: `ReplayProbe` + `HeldAt($FF8201/03/0D/0F)` and
  both banks' row descriptors at the boundary, against Hatari's `m w 0xff8205-0xff8209`
  at the same flip.
- **C** — terrain (11 100–11 700) and flag (12 400–13 200): unchanged by A (no counter
  writes there); compare RAM at the anchor by state, then check for per-line palette
  writes in those sections.
- **D** — re-anchor 15 000–15 500 and 17 500 on demo state and re-compare.

## 5. Traps confirmed this sitting

1. **Hatari's `screenshot` collapses a per-line palette**: at hit 12 784 its BMP holds
   three colours absent from the `$2F760` ramp both machines share in RAM; the picture
   is the frame's pixel indices under the capture-time palette. Use the RAM buffers
   (decode at the buffer's own stride and palette) or geometry only.
2. **The probe's `frame` boundary is the END of the slab** (`Engine.Run(frame *
   frameTicks)`): a `--ram-at F` dump and the trace rows tagged `F` cover clocks
   `(F−1)·641 024 … F·641 024`; the trace's tick 0 is not the field origin (line 96.09
   in this section).
3. **The demo's loop ends in `STOP #$2300`** and the `$0c3062` VBL handler resumes it at
   the flip (`$255C6`); a Hatari breakpoint on `$0C3062` hits at HBL 0 / cycle 136, the
   flip at HBL 5 / ~456 — the handler is not the frame job.
4. **A `:once` breakpoint armed at a gate fires at the first execution after it**, which
   in a transition frame can be mid-loop (`$20B02` at HBL 1.66) — arm the next marker
   from the flip's file (the template `/opt/data/cache/scratch-492/hatari-frame-timeline3.py`).
