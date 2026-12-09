# #94 after the clocking: the map is closed, the checker reads zero, and every script has its reading

Written 2026-12-09 UTC, on `94-the-clocking` (branched from `origin/main` `19f255f`, the #93 docs landing;
graded against `82b5580`, the campaign's parent, and against `19f255f`, this ticket's own). Every number is
Debug from `/opt/data/the-st-wt/94-the-clocking`.

## 0. Where the tree is

```bash
cd /opt/data/the-st-wt/94-the-clocking
git log --oneline -5
git status --short          # empty
```

**Landed 2026-12-09 as `7e31585`** (`Merge #94: the clocking and the closure — the microcycle named, 18
findings to zero, and 122 readings`, first parent `19f255f`), the branch pushed at `346adf3` and the ticket
and campaign #82 closed. `git diff 346adf3 7e31585 -- src tools tests scripts` is **empty**, so every stamp
below describes the code that is on `main` and not an ancestor of it; the landing printed 19 files changed,
six `create` rows (`M68000.Clock.cs`, `M68000.Exception.cs`, four handoffs) and **no `delete` row**, and the
shared checkout was fast-forwarded to `7e31585` with `D research/vendor` the only local change.

The branch is eleven commits: the five below carry the work, each graded on its own tree, and six follow with
the record, the successor's brief and four corrections (`84fe2ae`, `45c1a9c`, `7fbd555`, `e381dbf`,
`eda25e7`, `5948075`).

| commit | what | what moved |
|---|---|---|
| `45ce9ae` | `cpu(#94)` — `M68000.Clock.cs` exists; `Pins.CLK` reads `Microcycle.PhaseAt`; `ClocksAsync`/`Cycle` name the microcycle | nothing: `ab733cbd…`/`4b87d979…`, corpus 317 500 both columns |
| `2e909cb` | `comments(#94)` — the 18 findings to 0, comments only | nothing: the pair byte-identical, the guard empty |
| `b944937` | `docs(#94)` — 122 members carry the manual's sentence and its § | nothing: the pair byte-identical |
| `7dd6e7e` | `docs(#94)` — `design/cpu-silicon.md` §1 and §5 finished, `FINDINGS.md` row 95 | nothing |
| `e095f0d` | `check(#94)` — the comments checker joins the interface row | the row now reads `comment-states 0 findings`; nothing else |

## 1. What the ticket asked for, and what it got

| ask | the tree now |
|---|---|
| **the microcycle, named** | `M68000.Clock.cs` exists and is the map's `CLOCK GENERATORS` row: `Microcycle.Phase` (`Phi1`/`Phi2`) and `PhaseAt(tick)`, read by `Pins.CLK`; `ClocksAsync`'s summary names the microcycle's two clocks and the access's four and points at it. No field, no wait changed — the arithmetic is the inline modulus it replaced (`tick % 8 < 4`) |
| **the comments pass, checkable** | `comment-states.py --check src/TheST.Machine/Cpu/*.cs` **0 findings in 13 files** (the parent's 12 read 18); `--complete` 0 for ADDX/SUBX (`d100`, `d108`, `d180`, `d188`), MUL (`c0c0`, `c1c0`), DIV (`80c0`, `81c0`), EXT (`4880`, `48c0`), the status immediates (`003c`, `007c`, `023c`, `0a3c`) and the closing pair (`4e71`, `4e58`); the comments-only guard empty on every commit of the pass |
| **one quoted source sentence per member** | `M68000.Scripts.cs` **93 of 93**, `M68000.Instructions.cs` **29 of 29** — 122 members, each opening with a quotation and its §, the existing sentences kept as "what this code does". The other nine files are **not uniform**; the residue is measured in §3 |
| **`design/cpu-silicon.md` finished** | §1 says which eleven of the fifteen map files exist and names the two files the map lacks (`Arbitration`, `Instructions`); §5's placeholder became the campaign's divergence list — `SSW_N`, the `INL` filter, the entry's `n 2`, the `SR_SR` mask, the ruled short-frame order, the 24-bit pin mask, the tool's byte-branch listing, and two mechanical ones |
| **`FINDINGS.md` row** | row **95**, the `INL` filter: five candidate rules with their boot pairs, the held-four one reproducing the parent. The entry's `n 2` is row 91's third item, not a second row |
| **the skill** | `references/comments-pass.md` gains two traps (§1c's prose-line rule, §6's latch-hold measurement); `references/port-progress.md` §0 gains the #94 closure line. `references/silicon-shape.md` §7 and `port-progress`'s #93 row were **already** current — the brief's sentence about `SSW`/`INL` reading absent was stale, and re-taking it is the fix |
| **the closing measurement** | §6 |

## 2. The witnesses

| witness | before (`19f255f`) | after (this branch) |
|---|---|---|
| `comment-states.py --check` | 18 findings, 12 files | **0, 13 files** |
| `boot --frames 800` | `ab733cbd…` / `4b87d979…`, desktop 786 | same, at every commit |
| `--corpus mame` | 317 500 / 317 500, exact-clock 100.0 %, 127 files | same |
| `cpu-surface` | 0 divergences | 0 |
| members carrying a quotation and its § | Scripts 1 of 93, Instructions 0 of 29 | **93/93, 29/29** |
| `comments-inventory --jobs 10` | the brief's reading: 0 red of 1 331, 2 not scripts (not re-measured here) | **0 red of 1 331**, 2 not scripts (`aff1`, `facb` — the illegal lines have no listing) |

**The sharpest proof is not the unmoved pair.** Four of the five commits are comments, docs and one script
row, so the question the ticket really asks is "did a comment repair move a statement?" — and the answer is
the **code-line guard**: `git diff -U0 -- 'src/TheST.Machine/Cpu/*.cs'` minus the metadata lines and the
`//` lines reads **empty** on every commit of the pass. That is what says the 216 added lines landed inside
comments.
Second is the checker's own file count, 13 rather than 12: the new clock file is a file the pass had to be
right about from its first line.

## 3. What the ticket's `Done` does not yet meet

The quotation rule was applied in the two files the campaign's ports rewrote. The other nine files' members
keep their own tickets' §-cited readings in prose, not in the rule's form — measured on this tree:
`Decode` 0 of 52, `Sequencer` 5 of 7, `Exception` 5 of 11, `Registers` 2 of 2, `Arbitration` 1 of 1,
`SingleStep` 1 of 2, `M68000.cs` 6 of 44, `ControlStores` 7 of 63, `Clock` 0 of 1. That is a residue of
roughly 180 members, and it is not a comment pass: each needs a quotation written for what it does, which is
where most of this session's prose went for the 122. It is **#191** and named here so no later session reads
"122 of 122" as "the core".

## 4. What the session found beside the ticket

- **`Pins.CLK`'s window is two CPU clocks, not one.** The level is high for one clock and low for the next
  (`tick % 8 < 4`), so the pad's period is one microcycle; the old comment called it "the first half of the
  four-tick window", which is neither the arithmetic nor the part. Named, corrected, **not changed** — no
  row reads the pin, and whether the pad should carry one clock's period is the owner's call.
- **`o#w1`'s address in a comment was `pinl1`'s** (`00f`; the ROM has `2b9`), and the block named no charge —
  the index catches the address only after the charge exists, because the charge check short-circuits.
- **A prose line that opens with a state's name and address is parsed as a state.** Three `mulm*` headings
  did it: no charge, a duplicate in the method, and a 107-column "state line" that was a sentence. Trap added
  to the skill.
- **The `INL` row was missing from `FINDINGS.md`** though #93 measured it; it is row 95 now.
- **The four campaign tickets the tracker still shows open** (#85–#88) were walked against the tree: #85 and
  #86 have their `Done` met (the freeze test reads 0 divergences; every latch of #86's table is a field in
  `M68000.Registers.cs`), and #87 (`_pc`, `_opcodeAddress`, `_streamStart` all still exist) and #88
  (`BusState` is a two-value display, not S0–S7) do not. Closed and re-scoped on the tickets, not re-done.

## 5. Traps that turned out real

1. **A one-line `<summary>` takes the new line after it, not inside it.** Three members' summaries were
   `/// <summary>…</summary>` on one line; the insert landed after `</summary>`, outside the block. Expand
   the block first, then insert.
2. **The declaration parser that takes the last identifier before `(` takes a call.** `uint AddValue(…) =>
   (left + right) & SizeMask(size)` yielded `SizeMask`, so two helpers got a summary written for a method
   they are not. Read the inserted sites back; a duplicate summary is the tell.
3. **A new blank line is a code line to the comments-only guard** — two methods separated by one came back as
   `+` in the guard; the adjacency had to be restored exactly.
4. **The vendor symlink arrived self-referential** (`research/vendor -> /opt/data/the-st/research/vendor`
   while that path *is* the link): `microcode-walk.py` and `comment-states.py --complete` read nothing and
   say "listing: absent" while the corpus, the folds and the gate stay green. Repaired by deleting the loop in
   the primary checkout and re-running `scripts/fetch-m68000-microcode.sh` (pin `26f21525…`, `SHA256SUMS`
   checked); every worktree sees the repair through the symlink.
5. **A campaign-wide G8 is not measurable** — see §6: the desktop frame moved inside the campaign, so the
   pre-campaign parent and this tree have no shared desktop window, and the script refuses the delta in its
   own words.

## 6. The bar, as it stands

Two runs, because the campaign-wide parent cannot grade G8 and this ticket's own parent can.

### `scripts/cpu-shape-check.sh 82b5580` — the campaign's parent, stamp `runs/20261209T055902Z/shape`

| verdict | measured | status |
|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| folds | `5d3389ce…` / `05ff0dc3…`, desktop executed 786 (779, sampled 788), 37 650.5 pops | PASS |
| mono fold | `e0b21e33…` / `dc2c47a1…`, desktop 776, 7 162 780 instructions, 40 302.8 pops | PASS |
| G8 | parent 9.40 / 9.06 / 9.07 vs child 6.59 / 6.57 / 6.43 ms over the run, median −2.64 ms; **on the desktop 8.42 / 8.40 / 8.28 vs 6.25 / 6.24 / 6.06 (149 vs 390 frames a side)** | **FAIL — "not a comparison"** |
| interface | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok | PASS |

The red is the instrument refusing, not a regression: the campaign moved the frame at which the guest
*executes* the desktop's text (#140's honest device probing, 602 → 786), so the parent and this tree do not
share a desktop window, and neither do their workloads (34 122.2 vs 37 650.5 pops). **The twelve-ticket G8
delta is not measurable with this instrument.**

### `scripts/cpu-shape-check.sh origin/main` — this ticket's parent (`19f255f`), four runs

Run 2 is the first with the checker in the interface row (that commit is `e095f0d`); runs 2–4 grade the same
tree, so the series is the instrument's own spread.

| run | stamp | G8 desktop deltas (three pairs) | median | frames median | row |
|---|---|---|---|---|---|
| 1 | `runs/20261209T060409Z/shape` | +0.10 / +0.11 / +0.00 | **+0.10 ms** | 6.66 ms | PASS |
| 2 | `runs/20261209T061842Z/shape` | +0.10 / −0.10 / −0.11 | **−0.10 ms** | 6.80 ms | FAIL — absolute 6.80 above the 6.7 budget; **parent 6.76** |
| 3 | `runs/20261209T062647Z/shape` | +0.06 / −0.04 / +0.09 | **+0.06 ms** | 6.76 ms | FAIL — absolute 6.76 above the 6.7 budget; **parent 6.75** |

Every run carries the same four rows, all PASS:

| verdict | measured | status |
|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| folds | `5d3389ce…` / `05ff0dc3…`, desktop executed 786 (779, sampled 788), 37 650.5 pops | PASS |
| mono fold | `e0b21e33…` / `dc2c47a1…`, desktop 776, 7 162 780 instructions, 40 302.8 pops | PASS |
| interface | `cpu-surface` PASS (frozen); **`comment-states` 0 findings**; `gen.py` Sync+Folded, Release build ok | PASS |

The G8 series reads **+0.10 / −0.10 / +0.06 ms** on a desktop window of 390 frames a side and an identical
workload (37 650.5 pops both sides). The sign flips twice, which is the instrument's floor, not a win or a
regression; and the two absolute reds have the **parent** itself at 6.75–6.76 ms against a 6.7 ms budget —
both trees over, no foreign harness (`pgrep -f 'bin/.*net11.0/validation-harness'` empty, `loadavg` 0.26).
So: the delta is inside `parent + 0.3 ms`, the absolute is the host's, and the row is the owner's to read.
Not re-rolled for a green. The series is appended to **#176**, the ticket that argues the absolute budget is
a host reading — with the one extra fact this session gave: `validate.sh`'s G8 read **6.62 ms of a 6.68
budget** about ten minutes after the 6.80-median gate run, on the same branch.

### `scripts/validate.sh` — **FAIL, and it is `main`'s**

The ticket's own verification block asks for `validate.sh` PASS. It reads **FAIL** on this branch at
`check-blitter`:

```
ASSERTION 8 failed — IPL: a sample at 2081 is below the window (oldest held 227360, 221 overwritten)
         (#43 rule 3; design/scheduler.md §4)
   at ValueLog.OnAsked ← IndexAtOrAfter ← M68000.SampleIpl ← CheckInterruptAsync ← WaitForStop
   at BlitterChecks.Bench.Run ← TheTimetable
```

Reproduced **identically** in a detached worktree at `origin/main` `19f255f` (`check-blitter` alone, same
assertion, same three numbers), so it is the parent's and not this branch's: none of #94's code commits is in
the sampling path. It is filed as **#193**, with the first step; the other 1 296 rows of the run are `ok`,
including G5/G6 on the boot (desktop 786), G9's two typed boots, and G8 at 6.62 ms of a 6.68 budget. A red
gate does not license a merge — that is the owner's to read with the table.

## 7. The next session

`#87` — the address machine, and now a three-field ticket: `_pc`, `_opcodeAddress` and `_streamStart`, with
the frame rules as the derivation. Its brief is `docs/handoffs/the-st-87-the-address-machine.md`, written in
this session with the `bullet | the tree today` table (§1 there: two of the body's four bullets are already
landed), the witnesses, the bar and the traps — including the one this ticket learned, that a
campaign-wide G8 is no longer measurable.

The residue — the quotation rule in the other nine files — is the ticket filed beside this landing; it is
independent of #87 and can be taken by any session with a prose budget.
