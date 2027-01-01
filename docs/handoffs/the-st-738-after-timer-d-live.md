# #738 — after: Timer D is a live timer, gated on source 4's enable — the boot pays no wakes

> **Record, 2026-12-31** — ticket `laurentprudhon/the-st#738`, branch `738-timer-d-live-full`, PR
> [#739](https://github.com/laurentprudhon/the-st/pull/739). Base `4ae933c4` (`origin/main`).
> **Final code commit `e6a126b2`** (the gated design the owner ruled), bless commit `2f84a908`, **merged into
> `main` as `fb68e274`** (PR #739) on 2027-01-01. The ticket's first build,
> `42af7ee2` (always armed), is superseded and kept only for its measurement in FINDINGS §32.
> Gate on `e6a126b2`: `runs/20270101T210838Z` — **PASS, 4 256 ok / 0 FAIL**, G8 **7.79 ms** of 20.03 (budget 11.50, 6.88 on the desktop, n 1399, 68 249.9 pops).
> **Blessed by the owner 2027-01-01** (*"bless the pair and merge"*): the fold constants in
> `scripts/cpu-shape-check.sh` are applied on this branch and PR #739 merges (see §4); the gate was not
> re-run on the bless commit at the owner's word.

## 1. What landed

The owner lifted ADR 0013 §4's "Timer D stays arithmetic" ruling on 2026-12-31, then ruled the **gated**
shape the same day: Timer D's expiry is a date **only while source 4 is enabled** (`IERB` bit 4).

| piece | what is in `e6a126b2` |
|---|---|
| Timer D as a delay timer | `_dRemainder`; `UpdateTimerD(instant, oldField, newField)` mirrors `UpdateTimerC` on `TCDCR` bits 2–0 (stop captures the live counter and drops the residual, start continues, running change restarts from `TDDR`); `ExpireTimerD` in `Run()` (`TimerDExpiries++`, anchor `Channels.TimerD` 0x4A, `SetPending(4, Clock)`, reload from `TDDR`, 625/48 carry) is reached **only while enabled**; `_dRemainder = 0` in `ResetRegisters` |
| the gate | `NextDeadline()` includes `_dExpiry` only while `IERB` bit 4 is set (`TimerDEnabled`); while disabled, `CatchUpTimerD` rolls the phase forward in closed form at the accesses that see it — a `TDDR` read/write, a `TCDCR` write, an `IERB` write — with no wake, no anchor, no pending bit and no `TimerDExpiries` entry; enabling source 4 rolls the phase to now and arms the next expiry from it (pending cannot latch while disabled: `SetPending`'s rule) |
| the live `TDDR` read | `LiveCounter(_dExpiry, instant, _dCounter, Divider(_r[0x1D] & 0x07), false, _r[0x25])`, taken on a `TDDR` access's own `DS` edge (a read is its own DS edge, so every guest-visible read is exact; only the debug sampler sees the last `TDDR`-access capture); stopped load and armed running write unchanged; the `Sample()`/`ITimersView` view reports `dexp=none` while disabled |
| source 4 and the CPU | `SetPending(4, Clock)` through the existing gate (`IERB` bit 4, `IPRB` bit 4, `IMRB` bit 4, `VR=$40` → vector `$44`) |
| re-witnessed | `check-timers-interrupts` **67 ok / 0 notes** (was 59 / 3), `check-mfp-corners` **23 ok** (was 15), both trace boot goldens re-blessed, scripted legs unmoved, six alternating Release pairs, gate, docs |

The new rule in the design's words: **Timer D is a live counter whose expiry is a date only while source
4 is enabled; while disabled its rollovers are arithmetic at the accesses that see them and cost no wake;
the USART remains the stub and `TDO` stays dropped.**

## 2. Witnesses and the red proof

- `check-timers-interrupts` 59 ok / 3 notes → **67 ok / 0 notes**. The three ruled rows now assert the
  live values: `TDDR` at half a 20 000-clock period ≈ `$64 ±4` (was static `0xC8`); `CheckIntervalExpiry("D")`
  sets source 4 / `IPRB` bit 4 (was clear); `TheCpuPrograms` (g) takes vector `$44` (marker `0xA1`, was
  `0x00`). Added: D restart arms its own deadline, mid-period `TDDR` write is armed, stop/restart D twin,
  `/RESET` clears D's deadline, and **`TheDisabledTimerD`**: with source 4 disabled after ~9.6 silent
  periods there is no expiry, no pending bit, no date and **no timer D anchor**; the preserved count is
  the live remainder 1–3, not the reload 4; enabling source 4 arms the next expiry from the current
  phase and sets pending bit 4.
- `check-mfp-corners` 15 → **23 ok**: `ArmedWriteD` (÷100, source 4 enabled so the expiry is a date) and
  `TheLatchD` (TDDR live at the DS: `ba`, `b4` one Step later, `a7` with 08 armed in the data register).
- **Red proof**: the branch harness against the parent library (`4ae933c4` src) does not compile — 3
  errors, `TimerDExpiries` does not exist on the parent — and the three replaced rows are the parent's
  opposite passing proof (`TDDR = 0xC8`, `IPRB` bit 4 clear, marker `0x00`).
- Trace goldens: `check-mfp-trace` scripted unchanged (`53565343…`, 5 225 lines, 4 840 wakes); boot
  re-blessed `--boot-only` **218 905 → 219 062 wakes**, `3837fd09…` → `32cb303e…`, ladder agreed to
  frame 6, first moved at 12. `check-scu-trace` scripted unchanged (`ceb186d6…`, 29 807 lines, 29 422
  wakes); boot re-blessed `--boot-only` **7 134 840 → 7 135 545 wakes**, `db10fffa…` → `912f83e3…`.
  The moves are EmuTOS's own brief source-4 enable window in the early boot (`timer_d=167` over 1 400
  frames; the frame-12 divergence), where the guest now takes 167 real Timer D interrupts.
- **Speedball 2** (Pasti `c2ddc582…`): the `$0108B6` loop is gone; `final.ppm` sha256 `bc00805f…a7006`
  under EmuTOS 1.4 UK (matching the brief's scratch live-read build) and `6340cce7…` under TOS 1.62 UK.
- **Spectrum 512** (v1.01 disk, sha256 `1a6a7c18…`, the #693 handle; P1-patched copy sha256 `caefdd35…`,
  rebuilt from #693's byte table): launched from the desktop on EmuTOS 1.4 UK with the scripted pointer
  (`--click 800:33:44:d --click 1000:310:128 --click 1100:310:128 --click '1300:55:88:d'` —
  Disk A, two scroll-arrow clicks, the `SPECTRUM.PRG` icon). At frame 3000: `timer_d=1262` (1 095
  expiries after the launch), `pc 0206cc` (the app), `IERB=$70` (source 4 enabled), `ISRB=$10` (source 4
  in service), the Spectrum 512 menus on the tube (`SPECTRUM 512 ©87 TRIO INC. FROM ANTIC SOFTWARE`).
  The unpatched disk still hits C1's panic under EmuTOS (#693); the TOS 1.62 click route was not tuned
  past the A: window.

## 3. The cost — gated vs the always-armed counterfactual

The ticket built both shapes. **Always armed (`42af7ee2`)**: 8 524 341 expiries in 1 400 frames
(6 088.8/frame) and **+0.80 ms overall / +0.70 ms desktop, 6/6 pairs** (FINDINGS §32). **Gated
(`e6a126b2`)**: `timer_d=167` in the 1 400-frame boot; six adjacent alternating Release pairs (base
7.71 / 6.92 ms → gated 7.81 / 6.88 ms overall/desktop): **+0.10 ms overall (deltas +0.00, +0.04, +0.08,
+0.13, +0.24, +0.12) and −0.04 ms on the desktop window (−0.25 … +0.21)** — inside the pair's noise
band around zero, ~0.7 ms cheaper than always armed. The guest path moved the same way in both shapes
(instructions 17 103 054 → 17 100 107, pops 68 251.5 → 68 249.9, desktop 1121): the 167 Timer D
interrupts EmuTOS enables for itself. Allocation 0.00 MB a frame on both sides.

Why the arithmetic reading ("6 089 expiries × 118 ns = 0.72 ms") was not enough: it could not see the
always-armed pair's extra batches (+7 964 697), subscriptions (+30 444/frame) and anchors (+8 520 261),
nor the guest's own 167 interrupts; the gated shape is what it bought back.

## 4. The folds — blessed by the owner 2027-01-01 and applied

`scripts/cpu-shape-check.sh` now holds `EXPECT_DIGEST=b89e6db9`, `EXPECT_STREAM=07382306`,
`EXPECT_DESKTOP=1121`, `EXPECT_MONO_DIGEST=6683cf56`, `EXPECT_MONO_STREAM=9be8d6ec`,
`EXPECT_MONO_DESKTOP=1191` — the owner's word *"bless the pair and merge"* of 2027-01-01, with the dated
comment above the constants. The gate (`runs/20270101T210838Z`, PASS, 4 256 ok / 0 FAIL) was run on
`e6a126b2`, before this bless-only commit; **the owner asked that the gates not be run again**, so the
bless commit itself carries no new gate stamp.

| tube | before (`4ae933c4`) | after (`e6a126b2`) | desktop | pops | batches | instructions | bus cycles |
|---|---|---|---|---:|---:|---:|---:|
| colour | `82335cea…` / `8c4f675e…` | **`b89e6db9…` / `07382306…`** | 1121 → 1121 | 68 251.5 → 68 249.9 | 58 633 305 → 58 630 683 | 17 103 054 → 17 100 107 | 40 487 532 → 40 486 928 |
| mono | `12c25539…` / `7ab87ff8…` | **`6683cf56…` / `9be8d6ec…`** | 1191 → 1191 | 73 460.0 → 73 449.0 | 65 016 066 → 65 010 742 | 17 802 497 → 17 796 652 | 42 175 417 → 42 168 815 |

The move is the guest taking the 167 Timer D interrupts EmuTOS itself enables in early boot — not the
model's disabled timer: the always-armed build had the same guest counters and desktop frames, its
digests differing only by its 8.5 M disabled-expiry anchors/batches (colour `71652203…` / `e6a1ad5c…`,
mono `a4ffc68e…` / `efec8d5e…`, quoted in FINDINGS §32 and in the superseded `42af7ee2`).

## 5. Not found, and declared out of scope

- **USART stays the stub** (sources 9–12 never set) and `TDO` stays dropped, per the brief.
- The Spectrum 512 disk was fetched to scratch for the probe only (sha256 `1a6a7c18…`, matching #693's
  handle); it is not committed (ADR 0010 §4). The TOS 1.62 click route was left at the A: window.
- Gate skips `PLAY_DISK`, `WORDPLUS_DISK`, `TOS162_DIR` (owner's media, ordinary declared skips).
- No GPIP, Timer A/B or Sound behaviour changed.

## 6. Blessed and merged

The owner's word of 2027-01-01 (*"bless the pair and merge"*) closed the one blocking row: the four
constants and the two desktop frames (`b89e6db9…` / `07382306…` / 1121 and `6683cf56…` / `9be8d6ec…` /
1191) are applied in the bless commit (`scripts/cpu-shape-check.sh`), and PR #739 merged into `main` as
`fb68e274` on 2027-01-01. No gate was re-run after the bless at the owner's word; the gate of record stays
`runs/20270101T210838Z` on `e6a126b2` (PASS, 4 256 ok / 0 FAIL, G8 7.79 ms).
