# the-st — `#138` closed: the CPU's traces are the die's, one bus fact left, and the bar is 1 123

**Repo**: `/opt/data/the-st-states` (worktree of `github.com/laurentprudhon/the-st`) — `date -u` at writing
**2026-12-02 00:25 UTC**. `origin/main` = **`408c2ed`**, the tip this file lands on: `579edaf` (the six-byte
frame's order) and `408c2ed` (its bless) on top of `a125e10`, the disk path's landing.
**Tickets closed by this session**: `#94` (the campaign's closing map), `#142` (the decode's illegal
`LEA`/`PEA` encodings), `#138` (the short frame's write order). **Filed**: `#150` (the bus address is 24
bits). **Open in the CPU's neighbourhood**: `#89` (the 65 536-opcode golden), `#150`.
**Session type**: a run of small closings, each gated and pushed, then one re-bless on a moved base. **The
last full gate run was at `23c9bff`** — all four rows PASS. Everything after it (`#138`, the bless) was
measured row by row, and `#138` was pushed on the owner's word without a gate re-run; §1 says exactly what
was and was not read.

---

## 1. Where the tree is

| row | state on `408c2ed` | how it was read |
|---|---|---|
| corpus mame | **317 500 / 317 500 state, exact-clock 317 500 (100.0 %)**, 127 files | swept whole on the rebased tip (`a125e10` + `579edaf`) |
| folds | `run.digest` **`6eb496a1…`**, `run.stream` **`383024f4…`**, desktop **1 123**, 40 486.2 pops, 8 751 322 instructions, 20 921 735 bus cycles, `--frames 1 400` | child and parent booted in their own trees; the parent `a125e10` reproduced the previous bar `f5de0491… / ed9ba5d1…` exactly |
| G8 | **not re-read** after `23c9bff` (the budget is 11 ms since `#140`'s gate commit) | — |
| interface | **not re-read** after `23c9bff` (`cpu-surface` frozen, `gen.py` variants build) | — |
| comments pass | `--check` **0** in ten files; `--inventory` **0 red of 1 331**, 2 not scripts (`aff1`/`facb`) | swept in this session before the disk landing |

The bar's own history paragraph in `scripts/cpu-shape-check.sh` carries the three movements of 2026-12-01
(`#94`'s twelve families, `#140`'s device answer, `#138`'s frame order) and the reason each one is which
shape of fold it is — a **time**, a **record** and an **ordering** respectively.

## 2. The CPU's one leftover, and the instrument it lacks

**`#150` — the bus address is 24 bits.** On `TRAPV` record 001 the reference reads the handler's first
word at `f6b54c` and this core at `86f6b54c` (the vector's value is `86F6B54C`). Same data, same clocks,
same state: nothing in the corpus grades a bus address. The ticket carries the trace rows and the question
of where the mask belongs (the bus's address path, or each address build), and the check that keeps it
honest (`final.pc` must stay 32-bit).

**Nothing else on the trace differs.** The entry's trailing `n 2` is an artifact of the instrument, not the
machine: our `--trace` column lists only bus cycles, so the reference's idles have no counterpart — the
non-`n` sequences match row for row (the skill's trap 4). `#138`'s comment says so; do not file it again.

**`#89` — the 65 536-opcode golden — still does not exist**, and `#142` is the proof of what it costs: the
decode named eight illegal `LEA` classes and eight `PEA` ones for a whole campaign, and the fix's witness
is a hand comparison against `m68000gen.py`'s table. A dump of *opcode → entry point/line handler/family/
traps* turns the next decode change into a `diff`. It is the first thing a CPU session should build.

## 3. The map's frontier is not the CPU

`#131`'s chips campaign is on the input path: **`#144`** (the build), then `#145` (the 6850), `#146` (the
keyboard on the wire), `#147` (the pointer), `#148` (the resolver), `#149` (the acceptance row); `#137`
(Timer A's stub contract) unblocked by `#140`'s landing and still open. `#141` (the desktop bar's PC
sample) is the row that has already been re-expressed in the harness — `frames_to_desktop` is the frame the
guest first *executes* the desktop text, and the sampled figure is printed beside it, never gated.

## 4. Traps this session paid for

1. **`--trace`'s `pc` is `initial.pc − PcShift(corpus)`** (4 on the MAME corpus). Reading the JSON's own
   `pc` as the opcode's address made a real divergence (`TRAPV`'s `trpv3` read at `pc + 4`) look invented,
   and it cost a reread to undo. The handoff that named it was right; the JSON was not the place to check.
2. **A re-bless is a pair measured on the tree that pushes.** The disk path's landing moved the bar
   underneath a pair measured at `--frames 800` (desktop 602 → 1 123), so the earlier measurement was void
   the moment `a125e10` landed: rebase, then boot **both** trees at the bar's own frame count.
3. **G8's absolute row is the host, and the host is other sessions.** Two red rows in a row (parent
   10.6–11.1 ms, child inside the +0.3 slack) while another session's `boot --frames 1400` out of
   `/opt/data/the-st-wt/device` held a core; the next run, with `ps` showing no foreign harness and load
   0.5, read 9.74 ms median. Check for `validation-harness` in other worktrees before believing a red G8.
4. **An `ours:` paragraph goes *above* the state block, with a bare `//` between.** Placed after it, the
   block's charge parses as prose and `comment-states --check` reads "carries no charge" — the format's
   §2 rule, and cheaper to obey than to debug.
5. **A push without the gate is a comment on the ticket, not a silent shortcut.** `#138` landed that way on
   the owner's word; its comment names which rows were measured (corpus whole, folds both sides, the
   `diff`, the traces) and which were not (G8, interface).

## 5. What the next session should do, in order

1. **A full gate on `408c2ed`** — the first thing, because the tree has not had one since `23c9bff` and G8
   is unread. `scripts/cpu-shape-check.sh a125e10`, on a quiet host.
2. **`#150`**, or `#89`'s golden if the CPU's reading is what the session wants: the mask is a bus fact
   with one witness, the golden is the instrument the campaign kept missing.
3. Leave the frames alone: the 6-byte frame's order, the entry's leading read and the desktop's frame are
   the die's now, and a trace difference that survives them is a new finding, not a regression.
