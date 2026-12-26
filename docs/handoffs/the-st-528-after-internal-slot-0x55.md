# #528 after — `Sound.MicrowireLog` gets its own slot 0x55; 0x44 is `Channels.BlitterCommand`

**Session 2026-12-26** on `445e52e8` (#527's docs follow-up), branch `528-internal-slot-0x55`,
code commit `179b1910`, trace re-bless `a8a655ad`, docs `9ee6205e` and `c0c9b2d9`, merges of
`origin/main` `b64dc952` as `e1da054b` (#549/#550) and `e55bf0f1` as `a404b23b` (#551, docs-only);
merged as `c121171b` (PR **#582**) on the owner's word ("bless #528"); `bless(#528)` `5ea90a25`
on `main` cut the four fold constants; #528 closed with the graded table. The frozen pair:
colour `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops a frame; mono `12c25539…` /
`7ab87ff8…`, desktop 1191, 73 460.0 pops a frame.

The owner said "handle #528 here" in the turn he blessed #527. The clarify that asked which of
the two `0x44` channels moves timed out; the session took the documented alternative ("give
`Sound.MicrowireLog` its own id" — the next free slot above 0x54 is 0x55) and **its price forecast
was wrong**: I predicted no fold movement because EmuTOS's boot seemed never to write the
Microwire; the branch's own boot showed both digests and both streams moved. Reason: EmuTOS's
`dmasound_init()` calls `lmc1992_init()` (frames 6–12), which writes the LMC1992 volume command
through `$FF8922` → `Sound.StartMicrowire` appends one `MicrowireLog` record, and the channel id
0x44 → 0x55 is folded into both the digest and the stream. So this ticket also carries a bless
ask (four constants).

## 1. What landed

- `src/TheST.Machine/Chips/Sound.cs:124` — `MicrowireLog = Channels.Slot(0x55, "Microwire")` + doc
  note (0x44 is `Channels.BlitterCommand`; `Engine.Log` keys internal logs by id).
- `src/TheST.Machine/Channels.cs` — the coverage-audit next-free note names 0x55 and 0x56.
- `design/analysis-toolchain.md:308` — the Sound Microwire row reads slot 0x55 (#528).
- `src/TheST.Emulator/Analysis/Assets/SteDmaCapture.cs` — the collision paragraph and the
  `ScanMicrowire` comment say the slot is its own since #528; the `Driver == Sound.Id` filter
  stays as the defensive filter.
- `tools/validation-harness/SteDmaChecks.cs` — two witness rows in section 9 (`SlotIsNotShared`,
  a fixture program writing the blitter control word `$FF8A3C` = 0 and the Microwire frames):
  1. "BlitterCommand and Sound.MicrowireLog are two channels on two slots and two logs — 0x44
     and 0x55";
  2. "each log holds only its own driver's records — the blitter's control word in BlitterCommand,
     the Microwire command in MicrowireLog" (measured: BlitterCommand 1 blitter / 0 foreign;
     MicrowireLog 5 Sound / 0 foreign).
  `check-assets` **111 → 113** ok 0 FAIL.
- `tests/golden/boot-scu-wakes.txt` — re-blessed by the session (`check-scu-trace --boot-only
  --re-bless`, its own instrument's golden): boot chain hash `47433e34…` → `db10fffa…`, wake
  count identical **7,134,840**, ladder agrees to 6 frames and first moves at 12 (the Microwire
  records in frames 6–12); scripted leg unchanged (`ceb186d6…`, 29 807 lines); `check-mfp-trace`
  unmoved (`53565343…`, 4 840 wakes; boot 218 905 wakes). Both checks PASS unblessed afterwards.
- `.hermes/skills/` — all 11 `the-st-*` skills re-mirrored from the profile (the
  `the-st-analysis-toolchain` entries now state the fixed slot).

Red proof (Sound.cs stashed, both rows in): `check-assets` **111 ok 2 FAIL** —
`BlitterCommand id 0x44, MicrowireLog id 0x44, shared log True`;
`BlitterCommand: 1 blitter / 5 foreign record(s); MicrowireLog: 5 Sound / 1 foreign record(s)`.
Restored: 113 ok 0 FAIL.

## 2. What moved and why

`boot --frames 1400` Debug on the branch (`179b1910`), both tubes:

| | blessed (#527) | branch | moved |
|---|---|---|---|
| colour digest / stream | `fde44afc…` / `d059c301…` | `82335cea…` / `8c4f675e…` | both |
| colour desktop, instructions, bus cycles, batches | 1 121, 17 103 054, 40 487 532, 58 633 305 | identical | no |
| colour pops a frame (queue pops) | 68 251.7 (95 552 322) | 68 251.5 (95 552 168) | −0.2 / −154 |
| mono digest / stream | `be3e0e58…` / `7bceed69…` | `12c25539…` / `7ab87ff8…` | both |
| mono desktop, instructions, bus cycles, batches | 1 191, 17 802 497, 42 175 417, 65 016 066 | identical | no |
| mono pops a frame | 73 460.1 | 73 460.0 | −0.1 |

Mechanism: one Microwire record (EmuTOS `lmc1992_init`'s volume command) carried channel id 0x44
and now carries 0x55 — the id is folded into the digest and the stream. The small pops drop is
the collision itself: before, the shared log woke both chips' waiters on the other channel's
records; now each log wakes only its own subscriber.

## 3. The bar

- `validate.sh` on `179b1910` → `runs/20261226T085300Z`: 3 859 ok; 2 FAILs: `check-scu-trace`'s
  boot chain (hash only, re-blessed in `a8a655ad`) and G8 12.00 ms (the box carried a sibling's
  MSBuild; desktop 12.48).
- `validate.sh` on `a8a655ad` → `runs/20261226T093845Z`: **3 861 ok, 1 FAIL** (G8 **11.82 ms**
  of 20.03, budget 11.50, desktop 10.88, 68 251.5 pops a frame). Everything else PASS,
  including `check-scu-trace` and `check-mfp-trace` with the re-blessed golden.
- `validate.sh` on the merged tree `e1da054b` → `runs/20261226T104840Z`: **3 879 ok, 1 FAIL**
  (G8 **11.53 ms** of 20.03, budget 11.50, desktop 11.07, 68 251.5 pops; the box carried a
  sibling's `TheST.Host` serve shell from `/opt/data/the-st-wt/serve-main` at 82–100 % of a
  core). Everything else PASS, #550's lowering-table step included; trace checks PASS.
- G8 is the host's ambient reading, not this branch: the Release boot alone on the branch reads
  **11.98 ms** (desktop 11.01) at loadavg 0.77, and the unchanged parent `445e52e8` alone reads
  **12.19 ms** (desktop 11.06) at loadavg 0.87 — both over the 11.50 budget; same session at
  08:32 the child read 11.13 ms. Pops and folds are the branch's own; work counts unmoved.
- `scripts/cpu-shape-check.sh 445e52e8` on `a8a655ad` → `runs/20261226T102510Z/shape`: corpus
  **317 500 / 317 500** PASS; interface PASS; **folds FAIL** (`82335cea…` / `8c4f675e…`,
  desktop 1121) and **mono fold FAIL** (`12c25539…` / `7ab87ff8…`, desktop 1191) — the bless
  ask; G8 **FAIL on the absolute** — parent 12.59 / 12.41 / 12.42 vs child 12.47 / 12.32 /
  12.58 ms, deltas −0.13 / +0.08 / −0.05, median −0.05 ms on the desktop (11.39 / 11.43 /
  11.45 vs 11.26 / 11.51 / 11.40, 278 frames a side), pops 68 251.7 vs 68 251.5.
- `scripts/cpu-shape-check.sh b64dc952` on the merged tree `e1da054b` →
  `runs/20261226T113114Z/shape`: child `e1da054b` (clean), parent `b64dc952`. Corpus 317 500 /
  317 500 PASS; interface PASS; folds FAIL (`82335cea…` / `8c4f675e…`) and mono fold FAIL
  (`12c25539…` / `7ab87ff8…`) — the same ask; G8 **FAIL on the absolute** — parent 12.46 /
  12.42 / 12.23 vs child 11.81 / 12.41 / 12.37 ms, deltas −0.23 / +0.33 / +0.27, median
  +0.27 ms on the desktop (11.07 / 11.22 / 11.41 vs 10.84 / 11.55 / 11.68, 278 frames a side),
  pops 68 251.7 vs 68 251.5 — the sibling `TheST.Host` serve shell ran through this stamp too.
- Merged-tree fresh boots (`e1da054b`, `boot --frames 1400` Debug, each tube): colour
  `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops, 17 103 054 instructions, 40 487 532
  bus cycles, 58 633 305 batches; mono `12c25539…` / `7ab87ff8…`, desktop 1191, 73 460.0 pops,
  17 802 497 instructions, 42 175 417 bus cycles, 65 016 066 batches — identical to the
  pre-merge `179b1910` boot (the inbound range touches no machine file).
- Post-bless `scripts/cpu-shape-check.sh c121171b` on `5ea90a25` →
  `runs/20261226T115956Z/shape`: **corpus 317 500 / 317 500 PASS, folds PASS** (`82335cea…` /
  `8c4f675e…`, desktop 1121, 68 251.5 pops), **mono fold PASS** (`12c25539…` / `7ab87ff8…`,
  desktop 1191, 73 460.0 pops), **interface PASS**; G8 red on the absolute only — parent 12.43 /
  11.76 / 11.69 vs child 12.01 / 11.86 / 11.83 ms, deltas −0.17 / +0.21 / +0.23, median
  +0.21 ms on the desktop (11.24 / 10.89 / 10.76 vs 11.07 / 11.10 / 10.99, 278 frames a side),
  pops 68 251.5 both — host ambient ~11.9 ms (a sibling's `TheST.Host` serve shell from
  `/opt/data/the-st-wt/serve-main` stayed on the box), delta inside +0.6.

## 4. Traps that turned out real

- **Check the guest's own init path before forecasting a fold's movement.** I read the Microwire
  price as zero from a literal `$FF8922` grep over EmuTOS source that missed the `DMASOUND`
  struct macro; `bios/bios.c` calls `dmasound_init()` → `lmc1992_init()`, which writes the volume
  command during boot. The measured pair refuted the forecast; a slot id is folded into both
  folds whenever the boot writes that channel.
- A sibling session's MSBuild/Roslyn servers and a `check-emutos-reversible` ran on the box
  during both validate G8 readings; the Release boot alone on the parent (`12.19 ms`) is the
  proof that the absolute red is the host's ambient rate today.

## 5. What is left

Nothing for #528. The successor's brief is filed:
`docs/handoffs/the-st-531-cpu-pc-at-frame-boundary.md` (#531, the `Cpu.PC` study).
#546 (`scripts/hatari-shots.py`) is unrelated.
