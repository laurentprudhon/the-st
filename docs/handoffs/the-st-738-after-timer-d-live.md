# #738 — after: Timer D is a live timer again — TDDR reads the counter, expiry sets source 4, and the cost is measured

> **Record, 2026-12-31** — ticket `laurentprudhon/the-st#738`, branch `738-timer-d-live-full`, PR
> [#739](https://github.com/laurentprudhon/the-st/pull/739). Base `4ae933c4` (`origin/main`, the brief
> `docs/handoffs/the-st-738-timer-d-live-full.md`). Code + test + golden + design commit **`42af7ee2`**.
> Gate on that commit: `runs/20261231T152150Z` — **PASS, 4 253 ok / 0 FAIL**, G8 **8.24 ms** of 20.03
> (budget **11.50**, 7.40 on the desktop, n 1399, 68 249.9 pops a frame). `scripts/verify-book.sh` green.
> **The Debug fold pair moved by construction; the owner's re-bless is the one blocking row** —
> `EXPECT_*` in `scripts/cpu-shape-check.sh` is untouched (see §6).

## 1. What landed, per ask

| ask (§4 of the brief) | what is in `42af7ee2` |
|---|---|
| 1 — timer D as a delay timer (arm → expire → reload) | `_dRemainder`; `UpdateTimerD(instant, oldField, newField)` mirrors `UpdateTimerC` on `TCDCR` bits 2–0 (stop captures the live counter and drops the residual, start continues, running change restarts from `TDDR`); `ExpireTimerD` beside C's check in `Run()` (`TimerDExpiries++`, anchor `Channels.TimerD` 0x4A, `SetPending(4, Clock)`, reload from `TDDR`, 625/48 carry); `_dRemainder = 0` in `ResetRegisters`; `NextDeadline()` comment now four |
| 2 — the live `TDDR` read | `_dLatch = LiveCounter(_dExpiry, instant, _dCounter, Divider(_r[0x1D] & 0x07), false, _r[0x25])`; stopped load and armed running write unchanged |
| 3 — source 4 through the encoder and CPU | `SetPending(4, Clock)` uses the existing enable gate (`IERB` bit 4 = `0x10`), `IPRB` bit 4, `IMRB` bit 4 (`0x10`), `VR=$40` → vector `$44` |
| 4 — re-bless the witnesses, price the cost, update docs | `check-timers-interrupts` **64 ok / 0 notes**; `check-mfp-corners` **23 ok**; `check-mfp-trace` and `check-scu-trace` boot legs re-blessed (`--boot-only`), scripted legs unmoved; six alternating Release pairs (FINDINGS §32); gate PASS; design/ADR/M10/analysis-toolchain/book/FINDINGS updated; `Channels.TimerD` comment |
| 5 — end-to-end witnesses | Speedball 2 (Pasti `c2ddc582…`) reaches its intro under EmuTOS 1.4 (`final.ppm` sha256 `bc00805f…a7006`) and TOS 1.62 (`6340cce7…`, same screen one scroll line further); Spectrum 512's image is absent on this host (see §5) |

The new rule in the design's words: **Timer D is a live interval timer on `TCDCR` bits 2–0, the same law
as Timer C; `nextDeadline` is the minimum over A, B, C and D; the USART remains the stub.**

## 2. Witnesses and the red proof

- `check-timers-interrupts` red→green: 59 ok / 3 notes → **64 ok / 0 notes**. The three ruled rows now
  assert the live values: `TDDR` at half a 20 000-clock period ≈ `$64 ±4` (was static `0xC8`);
  `CheckIntervalExpiry("D", …)` sets source 4 / `IPRB` bit 4 (was clear; the helper's IPR choice also
  gained `D`); `TheCpuPrograms` (g) takes vector `$44` (marker `0xA1`, was `0x00`). Added: the D restart
  arms its own deadline, the mid-period `TDDR` write is armed, the stop/restart D twin, and `/RESET`
  clears D's deadline.
- `check-mfp-corners` 15 → **23 ok**: `ArmedWriteD` (÷100: one whole period from the control write, a
  mid-period armed `TDDR` leaves expiry and counter alone, the roll-over loads 16 and arms its period
  with the carry) and `TheLatchD` (TDDR live at DS: `ba`, `b4` one Step later, `a7` with the armed byte
  08 in the data register).
- **Red proof**: the branch harness against the parent library (`HEAD~1` src) does not compile —
  3 errors, `TimerDExpiries` does not exist on the parent `TimersAndEvents` — and the three replaced rows
  assert the parent's opposite behaviour (`TDDR = 0xC8`, `IPRB` bit 4 clear, marker `0x00`). The old rows
  are the parent's passing proof; the new ones cannot pass on it.
- Trace goldens: `check-mfp-trace` scripted unchanged (`53565343…`, 5 225 lines, 4 840 wakes); boot
  **218 905 → 743 248 wakes**, `3837fd09…` → `d30a1352…`, ladder agreed to frame 6, first moved at 12;
  last line `d=2 … dexp=64102439 … [timerD/ffff/0002@64102335]`. `check-scu-trace` scripted unchanged
  (`ceb186d6…`, 29 807 lines, 29 422 wakes); boot **7 134 840 → 7 135 545 wakes**, `db10fffa…` →
  `ee8775fa…`, first moved at 12 (the extra Timer D dates shift the SCU's wake instants by 705 over
  100 frames).
- Speedball 2: the `$0108B6` calibration loop is gone; EmuTOS final frame `bc00805f…a7006` matches the
  brief's scratch live-read build, TOS 1.62 reaches the same intro (`6340cce7…`, `pc $0008f4` vs
  `$0008f8`). Boot exits 2 because the game replaces the desktop, as the brief says.

## 3. The cost, and why the arithmetic reading was not enough

**Estimate before the build**: the wake-only floor = 6 008.7 expiries/frame × 118.1 ns (FINDINGS §31.3's
Timers wake mean) = **0.72 ms**; the quoted range was **0.7–1.4 ms**, because #63's identical cut measured
1.27 ms against its 0.67 ms projection (1.9×) — its pair also collected the chip's two re-arm
subscriptions per expiry, the 22nd log in every instant's trim and 4.35 M anchors of ring traffic, none of
which the wake bracket sees. **Measured: +0.80 ms overall / +0.70 ms desktop, 6/6 pairs** (`boot --frames
1400`, base 7.77 / 6.95 → 8.56 / 7.65 ms; `loadavg` 0.86–1.09; n 1399; alloc 0.00 both sides; pops
68 251.5 → 68 249.9). That is **131 ns an expiry** overall (115 ns on the desktop window) — the floor,
because `SimTask` (#168) removed the invisible machinery that doubled #63's pair.

What the multiplication did not contain, and the pair did: 8 524 341 expiries in 1 400 frames =
6 088.8/frame; **batches 58 633 305 → 66 598 002 (+7 964 697, +5 689/frame)** — a date every 104 ticks caps
the drain interval and splits batches that used to coalesce; **subscriptions 158 186 079 → 200 805 567
(+30 444/frame, 5 per expiry)**; **read_suspensions 115 085 355 → 123 604 170**; **anchors overwritten
+8 520 261**; Debug frame mean **94.67 → 100.81 ms** (+6.5 %). That is why the folds move by construction
and why the ticket priced the pair, not a single wake.

## 4. The folds — quoted for the owner's word (bless pending)

| tube | before (`4ae933c4`) | after (`42af7ee2`) | desktop | pops | batches | instructions | bus cycles |
|---|---|---|---|---|---|---:|---:|---:|
| colour | `82335cea…` / `8c4f675e…` | **`71652203…` / `e6a1ad5c…`** | 1121 → 1121 | 68 251.5 → 68 249.9 | 58 633 305 → 66 598 002 | 17 103 054 → 17 100 107 | 40 487 532 → 40 486 928 |
| mono | `12c25539…` / `7ab87ff8…` | **`a4ffc68e…` / `efec8d5e…`** | 1191 → 1191 | 73 460.0 → 73 449.0 | 65 016 066 → 72 924 855 | 17 802 497 → 17 796 652 | 42 175 417 → 42 168 815 |

Both desktops are unchanged; the guest's work is essentially unchanged (pops −1.6 / −11.0; instructions
−0.017 % / −0.033 %) — the records, not the guest, move the pair. Full shas: `7165220365b0…`, `e6a1ad5c…`,
`a4ffc68e…`, `efec8d5e…` (the branch's `boot --frames 1400` runs under `/opt/data/cache/scratch/738/boot-new`
and `boot-new-mono`).

## 5. Not found, and declared out of scope

- **Spectrum 512 was not re-run**: its TOSEC image (crc32 `7fc1679a`, handle `1a6a7c18938e6678`, 737 280
  bytes) is not on this host — the #693 `scratch-693` is gone and no blob matches that crc32/sha1. The
  guest path is graded by the source-4 / vector `$44` rows and M10's revision; the end-to-end row stays
  #693's.
- **USART stays the stub** (sources 9–12 never set) and `TDO` stays dropped, per the brief's declared
  out-of-scope. Timer output square-wave/pulse-width controls `0x09–0x0F` are unchanged (the oracles'
  delay approximation).
- The gate skipped `PLAY_DISK`, `WORDPLUS_DISK` and `TOS162_DIR` rows for want of the owner's disks —
  the ordinary declared skips, not failures.
- No GPIP, Timer A/B or Sound behaviour changed.

## 6. What is left — one row, the owner's

`scripts/cpu-shape-check.sh` still holds the old `EXPECT_DIGEST=82335cea`, `EXPECT_STREAM=8c4f675e`,
`EXPECT_DESKTOP=1121` and `EXPECT_MONO_*=12c25539 / 7ab87ff8 / 1191`. The bless asked on PR #739 and the
ticket: **`71652203…` / `e6a1ad5c…` / 1121** and **`a4ffc68e…` / `efec8d5e…` / 1191**. On the owner's word
the constants and the dated comment land in a follow-up commit on the same branch, `cpu-shape-check.sh
42af7ee2…` is re-run for its four verdicts, and the PR merges (`Merge #738: …`) with the record updated.
