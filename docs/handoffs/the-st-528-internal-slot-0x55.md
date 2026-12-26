# #528 — `Sound.MicrowireLog` gets its own slot 0x55; 0x44 is `Channels.BlitterCommand` (PR open on the bless)

**Executed 2026-12-26 on `445e52e8`** (branch `528-internal-slot-0x55`, code commit `179b1910`,
trace golden `a8a655ad`; record: `docs/handoffs/the-st-528-after-internal-slot-0x55.md`).

**One thing blocks the merge: the owner's bless of four fold constants.** Both the digest and
the stream moved on both tubes — colour `fde44afc…` / `d059c301…` → `82335cea…` / `8c4f675e…`
(desktop 1121, pops 68 251.5, batches 58 633 305); mono `be3e0e58…` / `7bceed69…` →
`12c25539…` / `7ab87ff8…` (desktop 1191, pops 73 460.0, batches 65 016 066). The move is one
Microwire record (EmuTOS `lmc1992_init`'s volume command through `$FF8922`) whose channel id
went 0x44 → 0x55; instructions, bus cycles, batches and desktops are identical and the pops
drop (−0.2 / −0.1) is the collision itself (the shared log's spurious cross-channel wake).
The ask: cut `EXPECT_DIGEST`, `EXPECT_STREAM`, `EXPECT_MONO_DIGEST`, `EXPECT_MONO_STREAM`;
`EXPECT_DESKTOP` and `EXPECT_MONO_DESKTOP` do not move. The trace golden
(`tests/golden/boot-scu-wakes.txt`) is already re-blessed on the branch (hash only, wakes
identical 7 134 840).

## What the tree hands you

- `Sound.cs:124` — `MicrowireLog = Channels.Slot(0x55, "Microwire")`; `Channels.cs` next-free
  note says 0x55/0x56; `design/analysis-toolchain.md:308` says slot 0x55; `SteDmaCapture.cs`
  doc/comment say the collision is gone (#528), driver filter kept as the defensive filter.
- `SteDmaChecks.cs` — two witness rows (two channels/two slots/two logs; each log only its own
  driver's records), `check-assets` 111 → **113** ok. Red proof: Sound.cs stashed → 111 ok
  2 FAIL (id 0x44/0x44, shared log True; 1 blitter / 5 foreign and 5 Sound / 1 foreign).
- Gate: `validate.sh` on `a8a655ad` → `runs/20261226T093845Z`: 3 861 ok, 1 FAIL (G8 11.82 ms
  absolute — host ambient: parent-alone Release boot 12.19 ms, branch-alone 11.98 ms); on the
  merged tree `e1da054b` (with #549/#550) → `runs/20261226T104840Z`: 3 879 ok, 1 FAIL (G8
  11.53 ms, a sibling's `TheST.Host` serve shell on the box). `cpu-shape-check.sh b64dc952` on
  `e1da054b` → `runs/20261226T113114Z/shape`: corpus 317 500 / 317 500 PASS, interface PASS,
  G8 FAIL only on the absolute (delta +0.27 ms, pops 68 251.7 vs 68 251.5), folds / mono fold
  FAIL on the four constants above — the ask.
- `tests/golden/boot-scu-wakes.txt` — `47433e34…` → `db10fffa…`, 7 134 840 wakes, first moves
  at frame 12; `check-mfp-trace` unmoved.

## Residue that is not this ticket's

- **#531** — a study: what `Cpu.PC` is at a frame boundary (`AU`, `M68000.cs:301`); its
  deliverable is an answer and a design decision, not code.
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs.

## Next ticket

**#531** — its brief is `docs/handoffs/the-st-531-cpu-pc-at-frame-boundary.md` (the `Cpu.PC` at
a frame boundary study; filed this sitting). #546 (`scripts/hatari-shots.py`) is unrelated.
