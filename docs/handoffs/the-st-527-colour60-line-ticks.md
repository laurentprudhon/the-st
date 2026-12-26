# #527 — `Colour60`'s line is 2 032 ticks; the block turnover wake moves the digests (closed)

**Executed and closed 2026-12-26** — code commit `6820baa3`, docs `5a0293d7`, merged as
`159b7366` (PR **#548**), bless commit `72e21e06` on `main`; ticket #527 closed with the graded
table. Record: `docs/handoffs/the-st-527-after-colour60-line-ticks.md`.

## What the tree carries

- `src/TheST.Machine/Chips/SystemControlUnit.Raster.cs:111` —
  `Colour60 = new(Line60Clocks * CycleClockTicks, 263, 34, …)` (2 032), matching `Raster.cs:553`
  and the doc comment at `:109`. `Colour50` and `HiRes71` unchanged. `Sound.RasterEntries` left
  where it is (no call site; the block is sized by the wake date, `BlockEnd`).
- `tools/validation-harness/SteDmaChecks.cs` — two witness rows in `BlockCutIsTheChipsOwn`
  beside the existing one: the 60 Hz nominal (`RasterNow.LineTicks == 2_032`, `Lines == 263`,
  534 416 ticks) and the reset 60 Hz block's whole 4 175 entries (both blocks). `check-assets`
  109 → **111** ok, detail line `tick 0/4175 entries, tick 534416/4175 entries`. Red proof quoted
  in the commit: A1 reverted → 109 ok 2 FAIL (`LineTicks=2288`, `LineTicks × Lines=601744`;
  blocks 4 171/4 171).
- The blessed folds (`scripts/cpu-shape-check.sh`, comment block above `EXPECT_DIGEST`): colour
  `fde44afc…` / `d059c301…`, desktop 1121, 68 251.7 pops, batches 58 633 305; mono `be3e0e58…` /
  `7bceed69…`, desktop 1191, 73 460.1 pops, batches 65 016 066. Streams, desktops, pops,
  instructions and bus cycles did not move; the moved date is the reset 60 Hz block's turnover
  wake at the field's wrap instead of 67 328 ticks past it; both wake-chain goldens unmoved.
- Gate: `validate.sh` PASS, 3 860 ok, 0 FAIL, `runs/20261226T061841Z`; shape check on the graded
  commit `1e98a4d0` → `runs/20261226T075134Z/shape` (folds red on the ask); post-bless on
  `72e21e06` with parent `159b7366` → `runs/20261226T083253Z/shape` **all four verdicts PASS**
  (G8 median 11.13 ms, delta −0.26).

## Residue that is not this ticket's

- **#528** — `Channels.cs:61` `BlitterCommand` and `Sound.cs:124` `MicrowireLog` both claimed
  `Internal 0x44`; taken in the same sitting (its own record).
- **#531** — a study: what `Cpu.PC` is at a frame boundary (`AU`, `M68000.cs:301`); its
  deliverable is an answer and a design decision, not code.
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs (filed by #544).

## Next ticket

**#531** (the study) once #528's branch lands — the owner schedules.
