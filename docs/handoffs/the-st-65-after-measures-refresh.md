# #65 after — the measures from zero, and the second clock

**Verdict: done.** The measurement campaign #65's 2026-12-28 orientation asked for is executed: the census
and the per-cycle split are re-taken from zero on the finished machine (FINDINGS §31), a workload that
boots and plays a disk is in the harness (`check-play`, four frame windows), the ladder is re-priced with
the new numbers, and `#65` stays open only as the ledger of the two rungs those numbers leave priced and
unbuilt.

- **Trees:** the-st `main` at `faadfc2f` (branched), the branch `65-measures-refresh` (merge of
  `origin/main` `7ddb7bff` in `486379ab`); `src/TheST.Machine` ls-tree `1cfd9ee2f836…` identical to
  `origin/main` — no machine source touched.
- **Brief:** `docs/handoffs/the-st-65-measures-refresh.md` (read at the tip, `origin/main`, 2026-12-28
  14:04; unchanged through the session).
- **Host:** WSL, 12th Gen Intel Core i7-12700H × 20 cores, shared — sibling sessions ran harness boots
  and builds through the session, `loadavg` 2.0–8.0 (`/proc/loadavg`, quoted per series).

## The commits

| commit | slice |
|---|---|
| `aa0097f2` | the play workload: `boot --scancode/--stick/--window/--peek-at` (the `keys` verb's `RawInjection`, posted at the same frame boundary; windows in the harness's own timing loop; a frame-boundary peek), `check-play`, the `validate.sh` skip row under `PLAY_DISK`, the usage text |
| `6cc02784` | the `cpu-dissection` replay fix: `AppendAnswer` writes MD before Answer (the order #467's machine writes and `EndCycle` reads) — without it a current trace diverged at cycle 4 |
| `486379ab` | merge of `origin/main` (`7ddb7bff`, docs-only: the #685/#686/#687 briefs) — sources unchanged above `6cc02784` |
| this docs commit | FINDINGS §31, this record, the closing brief |

No slice moved a machine line: `git ls-tree -r HEAD -- src/TheST.Machine` = `1cfd9ee2f836…` on both
`origin/main` and the branch; `git diff origin/main HEAD -- src` is empty.

## The witnesses

| witness | before | after |
|---|---|---|
| folds (Debug 1400 frames; census build, proved inert) | `82335cea…` / `8c4f675e…`, desktop 1121 (the bar) | **identical**; `pops_per_frame` 68 251.5 and every counter equal to the clean Release boot |
| the census's own counters | — | 111 422.1 chip resumes a frame; `pops_per_frame` 68 251.5 = 68 161.8 wire wakes + 89.7 stale; 43 260.3 held-date wakes; 10 404.4 find no work (9.3 %) |
| the chips' bill | §18: 13.55 ms of a 16.5 ms frame, machinery ~1.0 ms | **12.48 ms** of chips (CPU 6.33, SCU 5.13, Video 0.63, Timers 0.26, Controllers 0.10, Sound 0.02); machinery 0.31 ms; closes on the clean Release frame mean **12.42 ms** (`frame_n` 1399, loadavg 4.04) |
| `check-play --floppy <disk>` | — | **PASS** (1 m 18 s): exit 2 both runs, 8 schedule postings, peeks f1701 `0008 008b`, f2230 `0022 008b`, f2600 `3D172` 0000 / `3C33A` 0001 / `3C340` 008b 0100; two runs identical; windows boot 13.20/14.23, title 16.01/15.50, briefing 15.20/16.86, **play 16.72/15.88 ms** (loadavg 4.9–6.4) |
| `cpu-dissection check` (fresh 300 000-cycle trace) | could not replay at all (diverged at cycle 4) | **same_work yes**: 300 000 cycles, 158 076 instructions, pc `e0cdc2`, sr 2300, d0 `0001049a`, a7 `00000f16`, A/D resumes 425 377, B/C 0 |
| `cpu-dissection bench` (per-cycle split) | §15: suspension 421, state machine 42.7, work 40.8 ns/cycle | suspension **133–213 ns/cycle across the three load~4 series** (181 at load 8), async frame **8–20 ns/cycle** (38 at load 8), no-async work 101–107 ns/cycle — series in §31.7 |
| gate (`scripts/validate.sh`, `PLAY_DISK` set) | — | ****3153 ok, 1 FAIL****, G8 red at 14.07 ms of 11.50 (12.57 on the desktop), n 1399, `pops_per_frame` 68 251.5, `loadavg` 4.1–9.4 through the run (three sibling gates and two `TheST.Host` servers were live), stamp `runs/20261228T143715Z` |

**The sharpest proof is the census's closure, not any single number**: the per-chip bracket totals
12.48 ms against the clean boot's own 12.42 ms (`frame_n` 1 399) while the instrument reproduces both
folds and every counter of the machine byte-for-byte — the bill is the frame, and nothing in it is
unattributed except the ≤ 0.1 ms the hosts's spread hides.

## The findings (FINDINGS §31)

- **The desktop boot is mostly one polling loop.** 2 515 373 guest reads of MFP register 1 (GPIP) in
  1 400 frames — 1 796.7 a frame, every 264 ticks (8.25 µs) from frame 18.6 on = **20.7 s of the boot's
  28 s emulated time** and ≈2/3 of the guest's instructions: EmuTOS's empty-drive `timeout_gpip`
  (`bios/mfp.c`). Every read is an `MFPCS` record, so the Timers chip wakes 1 800 times a frame to
  re-arm deadlines a **read** cannot move: 90.7 % of its 2 195.8 wakes find no work, 0.23 ms of its
  0.26 ms. With the owner's disk mounted the poll drops to 398 reads a frame and Timers to 804 wakes.
- **A new ladder rung, priced, not built:** a guard on that re-arm wake (a write, or a moved deadline)
  is 0.23 ms a frame and a stream question (a removed wake renumbers arrivals — #44's precedent); it
  sits on #65's ledger beside L3.
- **L3 re-priced:** the CPU runs 1.28 wakes a bus cycle (1.42 resumes a cycle in the bench), so a
  one-dispatch fold removes 8 100–12 150 wakes a frame = **1.4–2.1 ms** at 171.2 ns a wake (the
  coroutine-frame part alone is 0.23–0.52 ms), not §15's 5.3 ms — an ADR 0009 readability decision, not
  a build.
- **L1, L2, L5 landed; L4 and L6 closed:** allocation 0.00 MB/frame and GC 0.00 ms/frame (nothing to
  pool); Timer D's 6 008.7 expiries a frame are 4.0 (Timer C only); the residual L6 said was never
  decomposed is the engine's resume path — 2.7–3.1 ns a wake, 0.31 ms — with the loop's rest inside
  the closure slack.
- **The play workload is priced in the same chips as the boot** (109 532 resumes a frame; CPU 36 619.8,
  SCU 67 243.0, Video 4 400.8, Timers 804.2) and its frame reads 12.06 ms (count build, 2 599 frames):
  the play window is the same machine doing the game's two-frame pass instead of the tick poll.
- **The budget is the owner's word, unchanged (11.50 ms).** Today's clean Release boot reads 12.42 ms
  at loadavg 4.04 on this shared box; the brief's 12.5 (with a session running) and the closing sweep's
  quiet ~11.1 agree with the host question, not a machine verdict.

## The bar as it stands

- **Gate** `scripts/validate.sh` on the branch, `PLAY_DISK=/opt/data/the-st/store/05a43357dff2f9ab.st`,
  stamp `runs/20261228T143715Z`: ****3153 ok, 1 FAIL** — the one FAIL is G8**; G8 red at 14.07 ms of 11.50 (12.57 on the desktop), n 1399, `pops_per_frame` 68 251.5, `loadavg` 4.1–9.4 through the run (three sibling gates and two `TheST.Host` servers were live); the play row green: 17 assertions, four windows (boot 12.95/12.22, title 14.18/14.23, briefing 14.47/14.31, play **14.26/14.08** ms); `check-blitter`
  **106 ok, 0 FAIL** (`blitter PASS` on a direct run); host 12th Gen Intel Core i7-12700H × 20 cores.
- **Folds:** the bar's pair, reproduced by the branch's machine code with the census build (inert);
  `scripts/cpu-shape-check.sh`'s constants `82335cea` / `8c4f675e` / desktop 1121 read the same tree.
- **The machine's hash:** `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` =
  `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9`, identical to `origin/main`.

## Traps that turned out real (numbered, for the next session)

1. **`cpu-dissection`'s replay was broken against a current trace and nothing in the gate says so** — the
   shape check gens and builds the bench, it does not replay a trace. `AppendAnswer` wrote Answer before
   MD; #467's machine writes MD then Answer. Fixed in `6cc02784`; a fresh trace (`boot --frames 120` Debug
   + temporary `DissectCapture`) replays to `same_work yes`.
2. **A capture for the bench must be trimmed from the front, never sliced**: `BusTrace.Load` reads the
   whole file; the 3.7 M-cycle 120-frame capture is kept as the first 300 000 cycles (cycle 0 is the
   reset), and `load` filters the IPL lines to the window.
3. **The census bracket's rent is 17.03 ns a pair in this binary** (17.03 / 16.60 / 17.58, three `null`
   runs) — 2.7–3.1 ns machinery a wake is the residual after that subtraction; without it the engine's
   path reads as 20 ns.
4. **The host was shared all session** (`loadavg` 2–8, sibling harness boots): the bench's absolute
   ns/cycle moved 1.7× between series 30 s apart (C 101.5 → 199.0 ns/cycle); quote the series and the
   loadavg, and use the census's own closure for the bill.
5. **`--peek-at` rows are `peek-at f<frame> <addr:x6>`** — a check parsing the line must format the
   address with the same `x6` width (an unpadded `3c33e` missed every row on the first try).
6. **`ST_CENSUS_MODE=count` is the only mode whose counts travel** — the count build reads 12.85 ms
   against a clean 12.42 ms; `mach` adds ~7.5 ms of timestamp rent (its own frame reads 19.9 ms).
7. **`git -C` / `ST_CENSUS_MODE=count time …`**: `VAR=x time cmd` fails (127) — `time` is a shell
   keyword, not a command; export the variable first.
8. **A `--window` value with more than three fields or a non-alnum name is refused by name** — run the
   §0 grammar once against a bad value before trusting a clean row (`boot --frames 20 --window x:0:20`
   and `--peek-at 0:100:4` both refuse with the field named).
9. **The stash list is the repository's, shared by every worktree** — a sibling's stash sits on the
   same stack as yours, and `git stash pop` while another session has stashed pops **their** work into
   your tree and drops it from the list (`#283`'s design edits landed in this worktree at 16:05 and were
   restored with `git stash store efbcc229 …`; this session's own stash was recovered the same way from
   its unreachable stash commit `b66a8ccc`). Hold docs in scratch files until the gate is done, or
   `git stash apply <sha>` and never `pop` on a shared repo.

## Found beside the ticket, with disposition

- **`cpu-dissection`'s answer order — fixed in `6cc02784`** (above).
- **Two chips are both named `"Disk"`** (`Chips/Disk.cs`, `Chips/Floppy.cs`) and **`Sound.Run` is the
  one remaining `async ValueTask` coroutine after #168** (1 wake a frame, 17.7 µs): recorded in §31.9,
  **not filed** — neither moves a reading (allocation is 0.00 MB/frame, the name is only a census key),
  so a two-line rename and a `SimTask` swap if a sweep asks.
- **The scratch instruments stay outside the checkout**: `/opt/data/cache/scratch-65/st-census`
  (WakeCensus + the boot census lines, inert), `/opt/data/cache/scratch-65/st-dissect` (temporary
  `DissectCapture` + the trace `/opt/data/cache/scratch-65/dissect`), and the run stamps of this
  session's series are in `/opt/data/cache/scratch-65/` (`br-*`, `census-*`, `bench-*.txt`).
- **#65's body** gets a dated status line (the campaign is executed; the rungs left are L3 re-priced
  and the MFPCS re-arm), and the ticket stays open as that ledger.

## What is left

No ticket residue from this sitting. The next sitting is already filed by siblings on `main`:
`docs/handoffs/the-st-685-seam-key-shift.md`, `the-st-686-wordplus-line-tail.md`,
`the-st-687-tos162-wordplus-halt.md` (#412's three findings, 14:21) and `the-st-690-*.md` (#690). The
brief for #65 is rewritten as the closing state.
