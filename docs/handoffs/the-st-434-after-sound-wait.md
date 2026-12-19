# #434 — after-record: the SCU's sound wait spins on a stale burst cursor (frozen shell)

> **EXECUTED — #434 is CLOSED (2026-12-19).** Merge **`0544000f`** (PR #438). Code `c7704eda` (the
> fix, the `check-sound` row and the `validate.sh` label, on the brief's `0e9dcaf9`); `origin/main`
> `898b2c0c` (#427, the debugger's views) merged as `1f4797ab`; `origin/main` `3b08826c` (#436, the
> dissection bench's view contracts, and the #428 brief) merged as `e0c8d038` — the graded tip.
> Gate `scripts/validate.sh` **`runs/20261219T220524Z`** on `e0c8d038` (clean tree, loadavg 0.66 at
> start): **PASS — 3 092 `ok`, 0 `FAIL`**, G8 **7.24 ms** of 20.03 (budget 7.50, **6.55** desktop),
> n 1329, **38 572.2** pops a frame, boot desktop 939; `check-sound` **124** assertions; G1/G2
> 6 255 506 digest words identical; debugger 36, machine-api 33, mem-history 18, layers 16.
> **No fold moved, no bless asked**: colour `6b42ff6e… / 859b4816…` desktop 939, mono
> `bba91c42… / 1bcfebfc…` desktop 929 — identical on `c7704eda`, `898b2c0c` alone, `1f4797ab` and
> `e0c8d038`. `cpu-tests --corpus mame` 317 500 / 317 500 on both columns. This record commit is
> docs only: sources identical between `e0c8d038` and the merge (`git ls-tree -r <ref> -- src tools
> tests '*.sln' | sha256sum` = `73e6da1f…` on both).

> **The two gate histories, written down.** `validate.sh` first read red on `c7704eda`
> (`runs/20261219T184218Z`, 2 973 `ok`, 1 `FAIL`): G8 7.83 ms, a sibling session's `check-debugger`
> at 100 % (loadavg 1.62 → 1.90, sampled), identical pops and folds; re-run quiet
> `runs/20261219T192239Z` **PASS** (2 974 `ok`, 0 `FAIL`, G8 7.13 ms, desktop 6.52). On the merged
> tip `e0c8d038` the gate read PASS at 7.24 ms. **The shape check's G8 row is red on the host only**
> on `e0c8d038`: `runs/20261219T223451Z` child 7.67 / 7.48 / 7.55 vs parent 8.24 / 7.44 / 7.54 ms
> (medians 7.55 and 7.54 — the parent itself above 7.50), desktop deltas −0.14 / +0.04 / +0.00
> (median +0.00, slack +0.6), pops 38 572.2 both sides, 390 vs 390 desktop frames;
> `runs/20261219T222825Z` child 7.66 / 7.61 / 7.42 vs parent 8.33 / 7.70 / 7.43; `runs/20261219T215849Z`
> child 7.75 / 7.70 / 7.54 vs parent 7.85 / 7.69 / 7.56. The quiet-host shape stamp
> `runs/20261219T194700Z` on `1f4797ab` (same SCU code) was **G8 PASS** (child 7.48 / 7.45 / 7.02 vs
> parent 8.20 / 7.30 / 7.30). Every other shape verdict on `e0c8d038` is PASS (below).

## 1. The defect and the fix

- **Symptom**: with DMA sound enabled (`SoundEnabled`) and no burst in flight, the SCU's wake loop
  spun synchronously at one instant; `Engine.Run` never returned and `MachineHost._gate` stayed held
  — the frozen shell of the owner's braindamage sitting.
- **Mechanism**: `SystemControlUnit.Run()`'s `SoundEnabled` await passed the four wires
  `Bus, DiskReady, Bg, SoundRequest` unconditionally. `ConsumeGrantChain()` returns on its first
  line while `_burstFifo` is null, so `_rdySeq` / `_grantSeq` stay behind the ring's newest RDY/BG
  record; `ValueLog.HasRecordAfter` ignores `Instant`, so `WaitForAwaiter.IsCompleted` was true on
  every pass (`Chip.cs` ORs over all wires passed, and the awaiter never suspends).
- **Fix** (`src/TheST.Machine/Chips/SystemControlUnit.cs`, `Run()`'s `SoundEnabled` branch): await
  `Bus + SoundRequest` while `_burstFifo` is null and all four wires only while one is published —
  the same rule `ArmBurst` already keeps. The ring side was not weakened: `ConsumeSoundRequest`'s
  future-record `break` stays deliberate. The other `await WaitFor(` sites in `src/TheST.Machine/Chips`
  were re-derived: none has a subscribed wire whose cursor its chip does not advance while the state
  permits.
- **Witness** (`tools/validation-harness/BlockChecks.cs`, `TheStaleBurstWake`, in `check-sound`):
  bench with sound on, no burst in flight, one RDY record in the ring, 2 s worker timeout.
  - unfixed tree, row in place: **FAIL** — no return within 2 s, WakeLoops **11 133 263**,
    MachineTime frozen at 3 992 of 641 024.
  - fixed tree: **ok** — MachineTime 641 024 of 641 024, WakeLoops 11 170, Events 9 921,
    1 RDY record. `check-sound` 123 → **124** `ok`; the `scripts/validate.sh` label bumped in the
    same commit.

## 2. The bar, met

| row | reading on `e0c8d038` (or the stamp named) |
|---|---|
| `check-sound` | PASS, **124 `ok`** (`validate.sh` `sound: 124 assertions`) |
| `check-sound-boundary` | PASS |
| `cpu-tests --corpus mame --quiet` | 317 500 / 317 500 state and exact-clock, 127 files |
| `scripts/check-layers.sh` | PASS — Host → Emulator → Machine (16 assertions) |
| colour fold (`boot --frames 1400`, Debug) | `6b42ff6e… / 859b4816…`, desktop 939, 38 572.2 pops |
| mono fold (`--monitor mono`) | `bba91c42… / 1bcfebfc…`, desktop 929, 41 207.8 pops |
| `check-scu-trace` / `check-mfp-trace` | green, goldens `8b1fabdb…` / `7cc4be79…` |
| `scripts/validate.sh` | **PASS** `runs/20261219T220524Z`: 3 092 `ok`, 0 `FAIL`, G8 7.24 ms (budget 7.50, desktop 6.55), n 1329, 38 572.2 pops a frame |
| `scripts/cpu-shape-check.sh 898b2c0c` (`runs/20261219T223451Z`) | corpus PASS, folds PASS, mono fold PASS, **interface PASS**; G8 red on the host only (series in the header; parent itself above budget, delta median +0.00 within slack, pops equal; quiet stamp `194700Z` PASS) |

## 3. The inbound ranges, and #436

- `1f4797ab` merged `origin/main` `898b2c0c` (#427: debugger views, sector ledger, `*.View.cs` →
  `*.Debug.cs`, `CheckDebugger.cs`). Merged tree proved: colour boot byte-identical on both sides,
  corpus 317 500 / 317 500 both sides, `check-sound` 124.
- `e0c8d038` merged `origin/main` `3b08826c` (#436 + #428's brief). **#436** was found by this ticket:
  after #427, `scripts/cpu-shape-check.sh`'s interface row failed building `tools/cpu-dissection`
  (75 `CS0246` errors on `898b2c0c` alone and on the merge; `ChipView.cs`'s chip views and
  `MachineView.cs`'s `ChipRuns` cannot be linked by the bench). Filed as **#436** with both runs
  quoted, fixed in its own ticket PR #437 (`3b08826c`): `CoreView.cs` holds the four chip-free view
  contracts (`ICpuView`, `CpuBusCycle`, `IBusView`, `IWireLog`), the bench links it; 75 errors → 0,
  interface row PASS. Record `docs/handoffs/the-st-436-after-dissection-build.md`.

## 4. What the session learned beside the ticket

1. **The spin is synchronous and invisible to the engine's own guards.** The SCU coroutine never
   suspends (`IsCompleted` true on the stack), so `Clock` and `MachineTime` freeze, no queue entry
   is made, and the SCU's inner `guard > 2000` only covers `while (due <= Clock)`. A witness must put
   a wall-clock bound around the run (the row's 2 s worker timeout) — a hang is not a FAIL line.
2. **`HasRecordAfter` ignores `Instant`** — a future or leftover record keeps `IsCompleted` true.
   The fix is the wire list, never advancing a cursor past a record the chip cannot drain.
3. **The freeze is not reproducible with `boot --floppy`** (the probe Host ran both braindamage
   images past 9 000 / 12 000 frames); it needs a DMA-sound guest setting `SCNTL` bit 0 with a stale
   burst cursor after floppy DMA. The bench is the deterministic gate; the owner's replay is #412.

## 5. Next

The owner's sitting round (#412) and its replay of the braindamage demo. The #428 brief
(`docs/handoffs/the-st-428-volume-and-program.md`, `c31d4bdb`) is on `main`, unexecuted.
