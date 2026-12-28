# #65 — the measures from zero on the finished machine, and a workload that plays a game

> **Closing state, 2026-12-28** (host wslc). The campaign is executed in FINDINGS §31 on
> `src/TheST.Machine` ls-tree `1cfd9ee2f836…` (machine sources of `main` at `faadfc2f`; the
> branch `65-measures-refresh` adds tools and docs only: `aa0097f2` the play workload, `6cc02784`
> the `cpu-dissection` replay fix, the docs commit that carries this file). The brief's own
> program is spent; what follows is the state the next sitting inherits. Ticket body: #65.

## Next ticket

No successor brief is filed by this sitting: siblings already wrote theirs on `main` while this
one ran — `docs/handoffs/the-st-685-seam-key-shift.md` with `the-st-686-wordplus-line-tail.md` and
`the-st-687-tos162-wordplus-halt.md` (#412's three findings, 14:21) and
`docs/handoffs/the-st-690-emutos-names-residue.md` (#690). Take one of those; #65 stays open only
as the ledger of the two rungs §2 prices.

## 1. What the tree hands you

**The measures from zero — `tests/performance/FINDINGS.md` §31 (2026-12-28, host wslc × 20 cores,
shared box, `loadavg` 2–8):**

- the census, from a scratch instrument proved inert by the folds (`82335cea…` / `8c4f675e…`,
  desktop 1121) and by every machine counter: **111 422.1 chip resumes a frame** — CPU 36 980.3,
  SCU 67 386.6, Video 4 401.5, Timers 2 195.8, Controllers 455.3, Sound 1.0 — 10 404.4 of them
  find no work (9.3 %), `pops_per_frame` 68 251.5 = 68 161.8 wire wakes + 89.7 stale, 43 260.3
  held-date wakes in no pop counter;
- the bill: **12.48 ms of chips** (CPU 6.33, SCU 5.13, Video 0.63, Timers 0.26, Controllers 0.10,
  Sound 0.02), of which the engine's resume path is **0.31 ms** (2.7–3.1 ns a wake) — closing on
  the clean Release boot's 12.42 ms (`frame_n` 1399, `loadavg` 4.04), allocation 0.00 MB/frame and
  GC 0.00 ms/frame;
- the workload: a desktop boot spends **20.7 s of its 28 s** in EmuTOS's empty-drive `timeout_gpip`
  loop (2 515 373 GPIP reads = 1 796.7 a frame, 264 ticks apart, ≈2/3 of the guest's instructions),
  and every read wakes the Timers chip on an `MFPCS` record — 1 800 of its 2 195.8 wakes a frame
  re-arm deadlines a **read** cannot move (90.7 % find no work, 0.23 ms);
- the ladder re-priced (§31.6): L1, L2, L5 landed; L4, L6 closed; **L3 = 1.4–2.1 ms** (the CPU is
  already at 1.28 wakes a bus cycle) for the same ADR 0009 readability cost; **the new rung — the
  Timers `MFPCS` re-arm wake — 0.23 ms**;
- the per-cycle split (§31.7): suspension **133–213 ns/cycle across the three load~4 series** (181 at load 8; 421 pre-`SimTask`),
  async frame **8–20 ns/cycle**, no-async work 101–107 ns/cycle — `cpu-dissection` replays a fresh
  trace again after `6cc02784` (`AppendAnswer` writes MD before Answer, §31.9).

**The second clock — the play workload (the ticket's other half):**

- `boot` gained `--scancode` / `--stick` (the `keys` verb's `RawInjection`, posted at the same
  frame boundary — never `--inject`), `--window NAME:FROM:TO` (a frame mean in the harness's own
  timing loop, warm-up excluded, reported never gated) and `--peek-at FRAME:ADDR:LEN` (a
  frame-boundary read in `probes.log`);
- `check-play [--floppy PATH]` runs the S4 start schedule — `0x14` @1300, `0x39` @1600, trigger
  `0x80` 1700–2100, right `0x08` 2200–2225, 2600 frames — and grades the guest's own words:
  f1701 `0x3C33E` `0008 008b`, f2230 `0022 008b`, f2600 `0x3D172` 0000 / `0x3C33A` 0001 /
  `0x3C340` 008b 0100, two runs identical. Without the owner's disk it is a documented skip;
  `validate.sh` carries it as a skipped row under `PLAY_DISK` (never a gate — the desktop boot
  stays G8's row). Run: `PLAY_DISK=/path/to/disk.st scripts/validate.sh`, or
  `tools/validation-harness/bin/Release/net11.0/validation-harness check-play --floppy <disk>`;
- window means on the loaded box: boot 13.20/14.23, title 16.01/15.50, briefing 15.20/16.86,
  **play 16.72/15.88 ms**; the census prices the play run in the same chips (109 532 resumes a
  frame, 12.06 ms a frame).

**Where the instruments live, and what is not in the tree:** the census copy
(`/opt/data/cache/scratch-65/st-census`, `WakeCensus.cs` + one call at each resume site), the
bench capture tree (`/opt/data/cache/scratch-65/st-dissect`, temporary `DissectCapture`, trace in
`/opt/data/cache/scratch-65/dissect`) and the run stamps (`br-*`, `census-*`, `bench-*.txt` under
the same directory). The owner's disk stays at `/opt/data/the-st/store/05a43357dff2f9ab.st`
(ADR 0010 §4 — never commit).

## 2. What remains — not this ticket's

- **L3, the folded dispatch, re-priced at 1.4–2.1 ms** — an ADR 0009 decision the owner takes, on
  #65's ledger; the census says the prize is 2.5–4× smaller than §15's projection.
- **The Timers `MFPCS` re-arm wake, 0.23 ms a frame** — a guard (wake on a write, or only when a
  deadline moves) and a stream question (a removed wake renumbers arrivals — #44); on the same
  ledger, not built.
- **The budget (11.50 ms) is the owner's word** (#467), unchanged: today's clean Release boot
  reads 12.42 ms at `loadavg` 4.04 on this shared box, the closing sweep's quiet reading ~11.1.
- **Named only** (§31.9): two chips named `"Disk"` (`Disk.cs`, `Floppy.cs`); `Sound.Run` is the
  last `async ValueTask` coroutine after #168 (0.02 ms a frame). A two-line rename and a `SimTask`
  swap if a sweep asks.

## Traps worth keeping

1. **`cpu-dissection` needs its `AppendAnswer` order** (MD before Answer, #467) — fixed in the
   branch; the gate only builds the bench, it never replays a trace, so a regression there is green.
2. **`--peek-at` lines are `peek-at f<frame> <addr:x6>`** — a parser formats the address at the same
   width, or it reads `(absent)` for every row.
3. **The census build's frame is not the frame**: `count` reads 12.85 ms, `mach` 19.9 ms (three
   `GetTimestamp` reads a wake); its counts and shares are the finding, and its inertness is the
   folds plus every machine counter.
4. **The box was shared all session**: the bench's absolute ns/cycle moved 1.7× in 30 s; quote the
   series, the `loadavg`, and the census's closure for the bill.
