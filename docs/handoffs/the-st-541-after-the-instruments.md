# #541 — the braindamage instruments, in the tree (after-record)

Written 2026-12-25 on branch `541-analysis-kit` off `origin/main` `b1e7f499`. Ticket #541 (filed
this sitting). Tools-only change: `src/TheST.Machine` untouched.

**Why.** Six braindamage sittings (#434 → #492, #540) rebuilt the same instruments in scratch
because the tree had none: a `ReplayProbe` csproj printing the SCU's per-frame state (`sp1…sp7`),
a Python dump diff (the animation-counter hunt at 12 400/12 401), a Python trace parse for a
span's duration (the #540 render), the skill's `decode-bank.py`, and the Hatari shot/RAM ladder
(`hatari-shots.py`). This landing moves them into the tree.

## What landed (`ca0a70e1`)

- **`analysis-cli probe --state-csv`** → `state.csv`: `frame,pc,instructions,video_base,va,line,cyc,w8201,w8203,w820d,w820f,w8260`,
  one row per frame boundary (`VideoBase`, `VideoAddressAt(at)`, `LineGeometryAt(at)`'s line and
  cycle, the five `HeldAt` bytes; `at = frame × 641 024`).
- **`analysis-cli probe --lines-at F,F,…`** → `lines-F.csv`:
  `line,tick,pc,video_base,va,w8201,w8203,w8205,w8207,w8209,w820f`, 313 rows — the state at each
  line start of the slab that begins at boundary F (`Engine.Run` stepped to `F×641 024 + n×2 048`;
  line 0 is the boundary itself and agrees with `state.csv`'s row F).
- **`analysis-cli ram-diff <a> <b> [--words] [--limit N]`** (`RamDiffCommand.cs`): changed bytes,
  changed pages (`{page, bytes}`), and the first `--limit` changed cells `{address, from, to,
  delta}` at byte or 16-bit big-endian word grain (signed 8/16-bit deltas, wrapping).
- **`analysis-cli trace-spans --trace <file> --from HEX --to HEX [--limit N]`**
  (`TraceSpansCommand.cs`): pairs each `--from` with the next `--to`; `lines`, `spans`, `minTicks`,
  `medianTicks` (upper middle), `maxTicks`, `rows` (`{fromLine, toLine, fromClock, toClock, ticks}`).
- **`scripts/hatari-shots.py`** — the shot/RAM ladder on `hatari-oracle.py` (`--break-pc`,
  `--hits`, `--dump-hits`, `--out`, `--timeout`; imports the oracle from its own directory; TOS
  default beside the script). Promoted from `scratch-492`; path fixes only.
- **`scripts/decode-bank.py`** — the group-interleaved bank decoder, now in the tree with
  `--stride` (256 default for the late-3D corridor, 160 for the 320-px terrain/cloth banks) and an
  inline palette option (`009,…,556` in addition to a palette offset).
- **Rows**: `check-probe` 42 → **49** (state.csv header / per-row format / last row vs the
  envelope / lines-5.csv 313 rows at `5×641 024 + n×2 048` / line 0 vs state.csv frame 5 / the two
  scripts parse under python3); `check-trace-diff` 18 → **34** (ram-diff: byte and word grain,
  deltas 512 / −254 / −16, pages, `--limit`, unequal lengths, lone file, unknown option;
  trace-spans: two spans, statistics, `--limit`, malformed row, missing `--to`).
- **Docs**: `design/machine-debugging.md` §4.1 (flags, the two new files), §4.2b (the two verbs),
  §4.3b (`hatari-shots.py`, `decode-bank.py`), §5 (the counts);
  `docs/handoffs/the-st-492-after-the-anchor-drift.md` and the #492 brief carry the corrected
  render numbers (618 896 ticks = 302.20 lines of 313, from `trace-spans`; the scratch parse's
  617 456 / 301.49 was one spin short), and
  `docs/handoffs/the-st-540-contention-render.md` is the #540 study brief written this sitting.

## Witnesses

| witness | before | after |
|---|---|---|
| `check-probe` (Debug harness, TMPDIR scratch) | 42 ok | **49 ok**, PASS |
| `check-trace-diff` | 18 ok | **34 ok**, PASS |
| `scripts/decode-bank.py` on a the-st terrain bank | — | `run2/ram-11069.bin` `$B3E00`, `--stride 160`, inline palette → 1 388 ink px, the same as the hand decode |
| `scripts/hatari-shots.py` from the tree | — | hit 1 of `$0c3062`: `shot-h1.bmp` + `ram-h1.bin` (1 MiB), swapped at 43.9 s, done 124.5 s |
| `analysis-cli trace-spans` on the #540 trace | 617 456 (scratch) | `--from 7ac --to 7dc` → 642 760 ticks; the render `$7B0`→`$7DC` 618 896 |

## Gates

- `scripts/cpu-shape-check.sh origin/main` → `runs/20261225T211558Z/shape`: child Debug and Release
  0 warnings, **corpus 317 500 / 317 500** both columns (127 files), **folds PASS** (colour
  `6c132185…` / `d059c301…` desktop 1121, 68 251.7 pops), **mono fold PASS** (`3e21ad1b…` /
  `7bceed69…` desktop 1191, 17 802 497 instructions), interface PASS; **G8 FAIL** on the absolute —
  parent 12.51 / 12.06 / 12.12 vs child 12.75 / 11.71 / 11.80 ms, deltas +0.22 / −0.29 / −0.51,
  median −0.29 ms on the desktop — both sides over the 11.50 ms budget (host reading: loadavg
  1.2–1.7 while the gate ran).
- `scripts/validate.sh` → `runs/20261225T212537Z`: 3 106 ok, one FAIL — the G8 Release boot
  **11.85 ms** of 20.03 (budget 11.50, 10.69 on the desktop), n 1399, 68 251.7 pops a frame;
  rows `probe: 49 assertions`, `trace-diff: 34 assertions`.
- A second `scripts/validate.sh` at 22:14 UTC → `runs/20261225T221429Z`: 3 106 ok, the one FAIL
  again G8 — 12.01 ms of 20.03 (budget 11.50, 11.28 on the desktop), 68 251.7 pops a frame; a
  sibling session's Debug build was running on the host at the time (loadavg 4.8 by the end).
- **G8 re-taken alone** on the quiet host (loadavg 0.34), `boot --frames 1400` Release →
  **g8=green, frame_mean_ms=11.25**, 68 251.7 pops a frame: the same workload, a second reading of
  one series. The folds unmoved on both tubes is the machine-untouched proof beside it
  (`git ls-tree -r HEAD -- src tools tests TheST.sln | sha256sum` =
  `cc8b21d7…` before the docs commit; `src/TheST.Machine` diff empty).

## Traps that turned out real

1. **A `StreamWriter` the `finally` does not dispose loses its buffer** — `state.csv` was 0 bytes
   until `stateWriter?.Dispose()` was added beside the five existing disposals in `ProbeVerb`'s
   `finally`. `lines-F.csv` worked because it is `using var` inside the handler.
2. **`--lines-at F` steps the engine into the slab that *starts* at boundary F**, not the one that
   ends there — line 0 equals `state.csv`'s row F, and a `--lines-at` on the last frame would run
   past the probe's own last instant (the check uses frame 5 of 58).
3. **A duplicate JSON key replaces the first** — `trace-spans` carried both `rows` (a count) and
   `rows` (the array) until the count became `lines`; `System.Text.Json` answered the second one
   and the check's `GetInt32()` threw on an Array.
4. **`ram-diff --words` is big-endian**: `a[0x10]=0x40` is the word `0x4000`, not `0x0040` — the
   first fixture asserted `0040` and the verb was right.
