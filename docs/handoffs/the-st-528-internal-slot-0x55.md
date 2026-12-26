# #528 — `Sound.MicrowireLog` gets its own slot 0x55; 0x44 is `Channels.BlitterCommand` (closed)

**Executed and closed 2026-12-26** — code commit `179b1910`, trace golden `a8a655ad`, docs
`9ee6205e`/`c0c9b2d9`; merged as `c121171b` (PR **#582**) on the owner's word ("bless #528");
`bless(#528)` `5ea90a25` on `main`; ticket #528 closed with the graded table. Record:
`docs/handoffs/the-st-528-after-internal-slot-0x55.md`.

## What the tree carries

- `Sound.cs:124` — `MicrowireLog = Channels.Slot(0x55, "Microwire")`; `Channels.cs` next-free
  note says 0x55/0x56; `design/analysis-toolchain.md:308` says slot 0x55; `SteDmaCapture.cs`
  doc/comment say the collision is gone (#528), driver filter kept as the defensive filter.
- `SteDmaChecks.cs` — two witness rows (two channels/two slots/two logs; each log only its own
  driver's records), `check-assets` 111 → **113** ok. Red proof: Sound.cs stashed → 111 ok
  2 FAIL (id 0x44/0x44, shared log True; 1 blitter / 5 foreign and 5 Sound / 1 foreign).
- The blessed folds (`scripts/cpu-shape-check.sh`, comment block above `EXPECT_*`): colour
  `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops, 58 633 305 batches; mono `12c25539…`
  / `7ab87ff8…`, desktop 1191, 73 460.0 pops, 65 016 066 batches. Both digest and stream moved
  on both tubes — one boot Microwire record (EmuTOS `lmc1992_init`'s volume command, frames
  6–12) changed channel id 0x44 → 0x55; desktops, instructions, bus cycles, batches identical,
  pops −0.2 / −0.1. `EXPECT_DESKTOP` and `EXPECT_MONO_DESKTOP` did not move.
- `tests/golden/boot-scu-wakes.txt` — re-blessed on the branch: `47433e34…` → `db10fffa…`,
  7 134 840 wakes, first moves at frame 12; `check-mfp-trace` unmoved.
- Gate: `validate.sh` on `a8a655ad` → `runs/20261226T093845Z` (3 861 ok, G8 11.82 ms absolute);
  on the merged tree `e1da054b` → `runs/20261226T104840Z` (3 879 ok, G8 11.53 ms absolute, a
  sibling's `TheST.Host` shell on the box); shape check on the merged tree
  `runs/20261226T113114Z/shape`; post-bless shape check on `5ea90a25` (parent `c121171b`) →
  `runs/20261226T115956Z/shape` **folds PASS, mono fold PASS, corpus PASS, interface PASS**, G8
  red on the absolute only (median 11.86 ms, host ambient; delta +0.21 ms, pops identical).

## Residue that is not this ticket's

- **#531** — its brief is `docs/handoffs/the-st-531-cpu-pc-at-frame-boundary.md`: what `Cpu.PC`
  is at a frame boundary (`_au`, `M68000.cs:301`); deliverable an answer and a design decision.
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs.

## Next ticket

**#531** — the study; brief on `main`.
