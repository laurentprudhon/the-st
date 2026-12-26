# #544 — the dot-sphere entry drift: the per-field loops are locked; the 22 fields are made in two transitions (closing state)

**Executed and closed 2026-12-26** (branch `544-dotsphere-entry-drift` off `1e98a4d0`; no brief
existed for this ticket when the sitting started — it was executed from the ticket body; this file
is its closing state). Record: `docs/handoffs/the-st-544-after-dotsphere-entry-drift.md`.

## What the tree hands you

The offset the #540 sitting found (`$922` at frame 10 000: 230 the-st against 252 Hatari) is
**not a section**: every locked per-field loop runs at the same rate on both machines, and the 22
fields enter in two transitions (frames are the #492 anchor index `F = hit + 6 215`; the-st's probe
samples sit 157.8 lines into a field and Hatari's per-field probe at the wrap, so a single event's
`F` can differ by 1 by phase):

| lump | the-st | Hatari | offset after |
|---|---|---|---|
| frame 7 500: both agree (`$74 = $29382`, `$D9C4 = $01FE`, `$2742A = $012C`) | — | — | 0 |
| late-3D hook `$29382` ends → `$215E2` in → `$215E2` out → ball hook `$2743A` in | 7 536 → 7 568 → 8 119 → 8 179 | 7 541 → 7 577 → 8 127 → 8 189 | **10** |
| ball section (`$2742A`, 300 fields, 1 a field) | 8 179 → 8 479 | 8 189 → 8 489 | 10 |
| `$D038` section (`$D9C4`, 510 iterations, 1 a field; 515 / 516 fields install-to-end) | 8 988 → 9 503 | 8 997 → 9 513 | 10 |
| dot-sphere entry: 30-field `jsr $100` wait, depacker, init tables, fade wait, hook `$828` | 9 514 → 9 732 | 9 525 → 9 752 | **22** |
| dot-sphere loop (`$922`, 498 fields, 2 fields an iteration, #540) | 9 732 → 10 230 | 9 752 → 10 252 | 22 |

- The demo counts fields: `jsr $100` = `clr.w $14; tst.w $14; beq $104; rts` (`$C30D6` sets
  `$14 = $FFFF` at every VBL), and the hook-cleared flags (`$D9CA` in `$D9CC`, `$864` in `$828`) are
  the same rule one level down. Locked loops take their scripted field count on both machines; the
  offset enters in the transitions, which run inside the VBL chain (the main thread is parked in
  `bra.s $213D0`, PC sampled `$213D4` through 7 536–8 118), where a step at the field edge can land a
  field later on the machine a few clocks slower — 24 clocks over the 154 724-clock dot-sphere
  render (#540).
- `src/TheST.Machine` unchanged; no new `design/emulator-limitations.md` row (no instant or term
  is involved: the model's timing and the demo's field count agree to the clocks measured in #540).
- Instruments and data: `/opt/data/cache/scratch-544/` — `run1..run5` (the-st probe runs: RAM grids,
  `--state-csv`, `--trace 9698:9732`, `--peek` 7 500–8 209), `hgrid*` (Hatari RAM grids),
  `hfields/` + `hatari_fields.py` (the per-VBL field probe: one breakpoint at `$c3062`,
  `:trace :file` firing every hit with `m w` word dumps), `hfields.json`.

## Residue that is not this ticket's

- The step inside each transition that crosses the field edge is not pinned (the lumps are
  aggregated; instrument: `CycleCounter` on both CPUs around the VBL chain's per-field work, as in
  #540). No ticket: nothing in the model is wrong and no display depends on it.
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs (a command line is
  split at the socket: `ERROR: given file '/op' doesn't exist!`); file a one-file fix there.

## Next ticket

**#527** — `docs/handoffs/the-st-527-colour60-line-ticks.md` (the successor brief on `main`).
