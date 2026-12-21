# What a G8 number actually measured, and when a delta is real

A frame-time reading is only an estimate of a machine change: the digest and the pop counts are facts, the
milliseconds are a reading of one host in one window. These are the mechanics that decide whether the
milliseconds mean what the sentence around them claims.

## The three numbers are not the same window

| field | what it covers |
|---|---|
| `frame_mean_ms` | every frame after the warm-up cut — **including any boot frames still inside it** |
| `frame_mean_on_desktop_ms` | the settle cut's own window: the frames after the desktop has been reached and settled |
| `frame_n` | how many frames the mean used |

The cut starts a fixed number of frames **after the desktop appears** (150 at the time of writing). So a
change that lengthens the boot moves the desktop later and shifts which frames the cut measures — and the
1400-frame mean can move by several tenths of a millisecond for a change that costs nothing per frame. Before
believing such a reading, re-run the pair at **twice** the frame count (2400): once both means have settled,
the delta is the cost and the earlier one was the window.

## The delta is the claim; the absolute is the host

- Build the **parent** in a throwaway detached worktree at the exact tip you will merge
  (`git worktree add --detach <dir> <sha>`, then the setup block: `tests/680x0/{mame,full}` symlinks, `roms/`,
  `scripts/fetch-m68000-microcode.sh`, a Release build). Two trees, one instrument set.
- Run them **interleaved in the same minutes** and keep every reading, not the best one.
- Judge on the median desktop delta (`G8_SLACK` and `G8_BUDGET` live in `scripts/cpu-shape-check.sh` — read them there, never from a document). Both sides over the absolute budget while the delta is
  green is the **box**: another session's 1400-frame boot or a resident host process is enough, and the
  parent's own figure is what proves it.
- `loadavg` is a weak signal on a many-core box — the competing **process** is the instrument. Check for a
  `validation-harness boot` of another worktree before blaming the change.
- **The consumer is often yours, and it is not a harness: it is the page server.** `TheST.Host` — the shell
  that serves `ui/` to a browser check — never exits on its own and holds a core at 100 %. A gate launched
  minutes after a page session read **7.31 ms** against the 7.00 budget; the same commit read **6.73 ms**
  (desktop 6.19) once `pgrep -af 'TheST[.]Host'` was empty. Sweep `pgrep -af 'TheST[.]Host|validation-harness'`
  before a gate and kill your own leftovers. **A sibling session's `TheST.Host` (reparented to init, same user)
  is the same cost and is not yours to kill:** pre-probe the gate's single Release boot
  (`boot --frames 1400 --out <dir>`, ~10 s) and launch the full gate only from a sub-budget reading, quoting
  every red and green attempt with its stamp — one tree read 6.75–7.26 ms across attempts while the servers
  held two cores.
- **The free discriminator: a red absolute row with an identical `pops_per_frame` is host load by
  construction.** The workload cannot have moved and only the mean did — 37 648.3 pops a frame in both the
  red and the green run above, same desktop window. That one line decides before any parent tree is built;
  keep the red series in the record beside the green one, with both pops figures, rather than deleting it.
- **A one-frame desktop-window mismatch is a `cpu-shape-check.sh` artifact, not a regression.** A
  guest-visible landing that moves `pops_per_frame` by a few points can move `frame_n` by one (`1254` vs
  `1255`), so the desktop windows read `390` vs `391` frames; the script records that as a G8 problem even
  when the child median is under budget and every desktop delta is inside `parent + 0.3 ms`. Quote the
  absolute, the deltas, the window lengths and both pops values; say the timing is not worse, and use
  `validate.sh`'s single-boot G8 row as the gate verdict rather than chasing the mismatch.

## The signature of a real per-frame cost

Quote these with the milliseconds, because they separate the two cases:

- `pops a frame` and `subscriptions a frame` unchanged (within a fraction of a percent) means the machine
  does the same work; a delta in the milliseconds is the window or the host.
- a moved `pops a frame` is the machine; a moved `suspensions a frame` of thirty in forty thousand is noise.
- a moved **digest with the stream unchanged** is bookkeeping; a moved stream is the guest reading something
  new and needs its own reason.

## Say which stamp, and what the stamp was for

A gate run quotes its stamp directory and the sha it graded. A merge that brings other sessions' code
invalidates it: `git diff --stat <graded-sha> HEAD -- src/ tools/ tests/` empty is the proof the stamp still
stands, and an empty diff belongs in the merge commit. Non-empty means re-run both gates — the shape check
with the *merge target* as its parent, so the delta row is measured against what the tree will land on.

## A failed absolute row is not a reason to re-cut the budget

The budget is the owner's (`design/validation.md`'s G8 row carries each ruling and its date). A session that
reads red brings: the child's and the parent's numbers, the pop and subscription counts, the load and the
competing processes, and the longer-window re-take. It does not move the bar.

## Recording a ruling (delta allowance or budget) — and why it may still red

- **A ruling lives in the constants, with the owner's word dated and the numbers it was taken on.**
  `G8_SLACK` / `G8_BUDGET` in `scripts/cpu-shape-check.sh` carry a dated comment (owner's word, child vs
  parent readings, what was tried before the ruling); the G8 row of `design/validation.md` repeats it. Grep
  the script for hard-coded copies of the old bar in its printed strings (`parent + 0.3 ms` in the bar
  column and the PASS line) and make them interpolate the variable, or the report quotes the pre-ruling bar.
- **The delta allowance and the budget fail independently: raising `G8_SLACK` does not green a row that
  reds on the budget.** `cpu-shape-check.sh` fails on `median frame > G8_BUDGET` (the `frame_mean_ms`
  over the whole run, boot frames included) before or beside the delta check, and whenever the desktop
  windows differ by a frame it falls back to the budget as the decider. Measured on one run after the
  allowance was raised 0.3 → 0.6 with the ruling recorded: windows 390 vs 391 (fallback), child median
  7.44 ms against budget 7.00 with parent 6.55–6.90 — still FAIL. Quote both numbers (delta and
  absolute) in the report; a second ruling on the budget — or a gate change for the one-frame window —
  is the owner's, not the session's.
- **Grade the ruling on the gate's own instrument, never the probe's.** A Release probe's min-CPU over
  the desktop window read child 4.57–4.70 ms against parent 4.00–4.03 (+0.57 ms); the gate's own
  wall-clock boot read 6.0–6.3 → 6.6–7.3 ms on the desktop and a 7.44 ms whole-run median for the same
  tree — the wall mean runs 1.5–2 ms above the CPU figure and the delta is larger too (+0.9). A ruling
  asked for with probe numbers is not the ruling the gate grades: run `scripts/cpu-shape-check.sh
  $(git rev-parse origin/main)` (corpus + folds + G8 pairs + interface, a few minutes on the reference
  host) and bring its own lines — parent/child desktop means, deltas, window lengths, pops — saying
  which instrument produced any probe figure beside them.
- **A re-cut of the budget touches four places; the harness constant is the source of truth.**
  `const double BudgetMs` in `tools/validation-harness/BootCommand.cs` writes `frame_budget_ms` and the
  `g8` verdict; `G8_BUDGET` in `scripts/cpu-shape-check.sh`; the prose comment in `scripts/validate.sh`;
  the G8 row of `design/validation.md`. Put the owner's word dated, verbatim beside the constant(s) and
  in the row, with the readings it was taken on (probe delta, gate desktop means, parent vs child).
  **Raise the bar with margin over the host's run-to-run spread, not at the quiet reading:** the same
  tree and constants produced child whole-run medians 7.40 / 7.71 / 8.10 ms and desktop deltas
  +0.56 / +0.74 / +0.93 over three gate runs (the parent's own figures moved 6.0 → 7.4 ms too), so a
  bar set exactly on the quiet number reds whenever a sibling session shares the box. Say so in the
  ruling recommendation.
- **A clean probe's desktop delta and the gate's desktop delta agree; their absolutes do not.** Probe
  min-CPU read child 4.57–4.70 against parent 4.00–4.03 (+0.57 ms); a clean gate pair run read desktop
  deltas +0.53 / +0.56 / +0.62 (median +0.56) with a 7.40 ms whole-run median — the gate's wall mean
  runs 1.5–2 ms above CPU time. Use the probe for the delta argument and the gate line for the
  verdict; never substitute one absolute for the other.
- **The like-for-like guard now tolerates a one-frame desktop-window difference (|pdx − cdx| ≤ 1).**
  `cpu-shape-check.sh`'s PY2 `same_window` loop used to require exactly equal windows; a landing that
  moves *when* the picture commits (the tube commits at the field wrap/VSYNC instead of the last active
  group) moves the probe's first desktop frame by one (390 vs 391 on every pair), so the guard appended a
  problem to every pair — a FAIL that is neither the delta nor the budget. The tolerance was added with
  the owner's word recorded; the desktop delta decides again and the budget still gates. Two or more
  frames apart is a real workload difference — do not widen the tolerance further.
- **Read the whole `problems` list on a red G8 row.** The row can fail on a non-numeric guard (window
  mismatch, no like-for-like delta) while both the delta and the budget pass; fix or report that guard
  separately from the timing numbers.

