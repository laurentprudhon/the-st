# #527 — `Colour60`'s line is 2 032 ticks; the block turnover wake moves the digests (closing state, PR #548 on the bless)

**Executed 2026-12-26 on `1e98a4d0`** (branch `527-colour60-line-ticks`, code commit `6820baa3`,
PR **#548** open; record: `docs/handoffs/the-st-527-after-colour60-line-ticks.md`).

**One thing blocks the merge: the owner's bless of the two digests.** The shape check's folds and
mono-fold rows are red on the moved digests by design — colour `6c132185…` → `fde44afc…` (stream
`d059c301…` unmoved, desktop 1121, 68 251.7 pops a frame, batches +1); mono `3e21ad1b…` →
`be3e0e58…` (stream `7bceed69…` unmoved, desktop 1191, 73 460.1 pops a frame, batches −1 052).
The question timed out in the session's own turn: silence is no, `EXPECT_*` untouched, PR left
open. On the owner's word: merge #548, then a `bless(#527)` commit on `main` cutting
`EXPECT_DIGEST` `6c132185` → `fde44afc` and `EXPECT_MONO_DIGEST` `3e21ad1b` → `be3e0e58` and only
those, with the cause in the script's comment block, proved by a fresh `boot --frames 1400` on
each tube; then close #527 with the graded table.

## What the tree hands you

- `src/TheST.Machine/Chips/SystemControlUnit.Raster.cs:111` —
  `Colour60 = new(Line60Clocks * CycleClockTicks, 263, 34, …)` (2 032), matching `Raster.cs:553`
  and the doc comment at `:109`. `Colour50` and `HiRes71` unchanged.
- `tools/validation-harness/SteDmaChecks.cs` — two witness rows in `BlockCutIsTheChipsOwn`
  beside the existing one: the 60 Hz nominal (`RasterNow.LineTicks == 2_032`, `Lines == 263`,
  534 416 ticks) and the reset 60 Hz block's whole 4 175 entries (both blocks). `check-assets`
  109 → **111** ok, detail line `tick 0/4175 entries, tick 534416/4175 entries`.
- Red proof quoted in the commit: A1 reverted with both rows in → `check-assets` 109 ok 2 FAIL
  (`RasterNow.LineTicks=2288`, `LineTicks × Lines=601744`; blocks 4 171/4 171).
- `Sound.RasterEntries` (`Sound.cs:1192`) left where it is (no call site; the block is sized by
  the wake date, not by it).
- Gate: `validate.sh` PASS, 3 860 ok, 0 FAIL, stamp `runs/20261226T061841Z` (G8 11.08 ms of 20.03,
  budget 11.50, 10.09 desktop; both trace goldens PASS and unmoved); `cpu-shape-check.sh
  1e98a4d0` stamp `runs/20261226T075134Z/shape` (corpus 317 500 / 317 500, G8 PASS median
  11.17 ms delta −0.08, interface PASS, folds/mono-fold FAIL on the bless ask). `origin/main`
  moved to `23d01d64` (#544, docs only) after the gate; sources unchanged above `1e98a4d0`.

## Residue that is not this ticket's

- **#528** — `Channels.cs:61` `BlitterCommand` and `Sound.cs:124` `MicrowireLog` are both
  `Internal 0x44`; needs the owner's ruling on which channel moves (the next sitting's owner
  decision).
- **#531** — a study: what `Cpu.PC` is at a frame boundary (`AU`, `M68000.cs:301`); its
  deliverable is an answer and a design decision, not code.
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs (filed by #544).

## Next ticket

**#527's bless is the one pending act**; after it closes, the next sitting is **#528** (owner's
ruling) or the **#531** study — the owner schedules.
