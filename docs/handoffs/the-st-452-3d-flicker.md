# #452 — the braindamage 3D part — CLOSED: the timer-B frame job at the manual's clock (DTACK one bus cycle past the assertion, on the external-slot grid)

> **Closing state, written 2026-12-20 on the merged tree (`origin/main` `419e3717`, merged into
> `452-3d-flicker` at `4be4697f`; bar commits `c35a9b7a` bless and `7e3be6d2` re-cut). Ticket #452,
> parent sitting #412. Closed by PR #466.**
> Sitting 1's landing: PR #454, merge `1ba6379c` (`docs/handoffs/the-st-452-after-3d-flicker.md`).
> Sitting 2's record: `docs/handoffs/the-st-452-after-the-clock.md`. Evidence outside scratch:
> `/opt/data/cache/stuck2-452/` (oracle, traces, pictures); sitting 2's scratch:
> `/opt/data/cache/scratch-452/`.

## 1. What the tree hands you

| mechanism | the tree today at `7e3be6d2` |
|---|---|
| **The bus answer rule** | `SystemControlUnit.AckStrobe` (`src/TheST.Machine/Chips/SystemControlUnit.Phases.cs`): the answering instant is the earliest **external-slot** instant (`SlotTicks` mod `CycleTicks`, phase 8) at or after `assertion + CycleTicks` — 4 clocks zero-wait from phase 8, 6 clocks from phase 0 (one slot lost). `design/system-control-unit.md` §3 and the §5 CPU row carry the sentence; `check-phases` recomputes it from the design's words; `check-bus`'s S5 row accepts the zero-wait cycle (`halves == 8`). |
| **The demo** | braindamage replay (`boot --floppy A --insert-at 2300:B`, A = `/opt/data/the-st/store/9079582d5988370c.msa`, B = `e5afa1ae565c150c.msa`): the address error at `$2204D` / parked `$31A`/`$31E` never occurs; a 12 000-frame run goes past the old crash instant. Per field 10 508–10 546 instructions and 5 400–5 438 `$213D0` spins (Hatari 10 347–11 270 / ≈4 600); heavy path `$21634` → `rte` 83 276 clocks (was 140 252; Hatari ≈83 000). The flicker fields (old frames 8618–8621) are gone and the sequence advances 8615/16/17 → 8622/23/24 in six fields. RAM at heavy hits 1/5/9 differs from Hatari by 8–15 bytes of stack residue only (the sound-DMA state agrees too). |
| **The calibrations** | `b3c239f0`, `370ef3d7`: `check-palette` (bus delay 16 895), `check-reset` (reset loop 4 500), `check-timers-interrupts` (c) (no-op level-2 HBL vector 26), `check-sound-boundary` (frame count from the first grant), `check-video-oracles` (linewidth reads at `lineStart − 8`), `check-assets` §5 (`Delay(13 700)`), `check-disk-mediach` (in-frame sampling at 512 ticks; `DesktopFrame` 1 400). All green. |
| **The boot's movement** | EmuTOS's empty-drive probe is a `flopcmd`/`_timeout_gpip` machine (1.5 s MOTORON / 3 s MOTOROFF, chosen from the MOTORON bit `flopvbl` latches every 8th VBL), so the bus timing moved the desktop frame: **1124 colour (was 939), 894 mono (was 929)**; last probe timeout at frame 1 304. Work counts: colour 16 623 189 instructions / 39 344 649 bus cycles / 66 450.5 pops a frame; mono 13 529 167 / 32 563 117 / 64 862.5. `boot --floppy` replays are unchanged in kind — only the frame numbers of demo-relative anchors moved (3D part now begins at frame 7729; the oracle's `rv9/10/11` map to frames 9059 / 9808 / 10557). |
| **The bar** | Folds blessed (`c35a9b7a`): colour `654642d0… / 7288a4c4…` desktop 1124 66 450.5 pops; mono `309aa22f… / 3ce6c8c7…` desktop 894 64 862.5 pops; wake chains re-blessed (SCU 7 179 095 wakes `31dc978f…`, MFP 211 784 wakes `d74cbf07…`). G8 budget re-cut (`7e3be6d2`): **11.00 ms** in `scripts/cpu-shape-check.sh` `G8_BUDGET`, `BootCommand.cs` `BudgetMs`, `design/validation.md`; the quiet-host quiet-child measure was child median 10.75 ms (10.95/10.75/10.74) against parent 7.23/7.05/7.09. Corpus 317 500 / 317 500 both columns; `check-scu-trace` and `check-mfp-trace` PASS. |

## 2. The residue that is not this ticket's

- **#467** — assertions standing in the internal slot (phase 0) still answer in 6 clocks, and
  the `$21718` sprite loop's blit stall is 160/164 clocks against Hatari's ~150: per iteration 568
  clocks (nominal 558), and from hit 5's entry the VBL still lands at instruction 1 181 against
  Hatari's 1 236. The mechanism: a 4-clock answer from phase 0 would write the read-data record on
  `Wires.Md` at a phase-0 instant, where the video's group deliveries (four `Md` records per 64
  ticks at phase 0 mod 16) sit — the shared wire collides. A wire-level fix (or separating the
  video's group records from the CPU read-data channel), not a second `AckStrobe` formula.

## 3. Traps worth keeping

1. The external-slot grid (phase 8) is load-bearing: a zero-wait rule for phase-0 assertions reds
   the boot through the shared `MD` wire (TOS panics; `check-io-widths` `$FF9203` reads `$0000`).
2. Any change to the guest's speed inside a frame can flip EmuTOS's floppy-probe `motor_on` sample
   and move the desktop frame by a whole timeout (~150 frames). `check-disk-mediach` samples the
   guest's `flopvbl` selection inside the frame for that reason.
3. A `dbra` iteration is 12 clocks = 48 ticks on the four-clock bus (was 64); delay loops calibrated
   to the old figure are ~33 % off.
4. Prune `runs/` bulk files (`run.digest`, `run.stream`, `run.batches`, `run.tail`) before a grading
   run — a session's gates leave ~2 GB.

## Next ticket

**#447 (S9)** — *the metal in reversible C*: brief already on `main`,
`docs/handoffs/the-st-447-s9-the-metal.md` (filed by #460's closing session). **Small alternative:**
#461 (or #456). **The owner picks between them.**
