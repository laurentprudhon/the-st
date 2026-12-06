# `#90` brief — the sequencer, second half: the vocabulary

**Revised** 2026-12-06 16:00 UTC on `wslc`, after the **vocabulary half** landed: `#90` is whole on the
branch. **Tree**: the branch's base is `f6fdef2` (the `#172` merge; `main` has since read `429ce29`); the
work is on **branch `90-sequencer`**
(`/opt/data/the-st-wt/90-sequencer`), five commits, **PR #179**. The readings in §1/§3 were re-taken on
that branch, not inherited — and §3's fold pair now carries the command that produced it, because the
one it used to quote was the 1 400-frame gate boot's.

**Next ticket**: nothing on `#90` — both halves are in, and the merge is the owner's word
(`docs/handoffs/the-st-90-after-the-vocabulary.md` is the record). The campaign's remaining design
tickets are **`#93`** (the exception logic: `A0S`'s continuations, `SSW`, the frame orders), **`#92`**
(what counts: `AU`'s six low bits, `PREN`'s walk, `DCR`'s one-hot line — the one condition `#90` could
not construct) and **`#91`** (the datapath). `#92` is the smallest. The owner picks.

## 0. The one thing first

```bash
cd /opt/data/the-st && git fetch origin && git log --oneline -1        # f6fdef2 (main)
git worktree list | grep 90-sequencer                                   # reuse it, do not re-create it
cd /opt/data/the-st-wt/90-sequencer && git status --short && git log --oneline -5
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden | head -1    # 65 536/65 536
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-vectors | tail -1   # 60 167/60 167
tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame | head -1  # 317 500
python3 scripts/decode-illegal-census.py | head -4                                       # 0 / 0, empty queue
```

`tests/680x0/mame`, `tests/680x0/full` and `research/vendor/` are already symlinked in that worktree
(git-ignored; they must not be committed).

## 1. What the tree hands you

- **The timing half is done** (`2b7405b`, `0355ef0`, `9530b47`, `f29dd89`). `M68000.Timing.cs` is
  **deleted**; `InstructionOwnClocks`, `AluOwnClocks`, `LeadsOwnClocks`, `_own`, `_eaCharged` and
  `ExecuteWithLeadingClocksAsync` are gone. A charge is an `int clocks` in the script's frame, flushed as
  one `ClocksAsync(clocks)` at the start of the next bus access and once at the end — with
  `ClocksAsync(n, prefetch: true)` where the closing read rides inside the wait. The address machinery's
  one idle per instruction is `EaAddressAsync` vs `EaAddressAfterIdleAsync`, and a `-(An)` **destination**
  block has no idle state at all (281 `MOVE.b` records say so).
- **The vocabulary half is in** (`8731059`): `M68000.Sequencer.cs` holds the two formats
  (`FormatI(Ty)`, `FormatII(Nmba, Cbc)` + `Target`), the selector's two constructors (`NextByA1`,
  `NextByA0` — the dispatcher reads `Ty`), and the branch unit: `BranchCondition`, 19 of the die's 21
  CBC codes over 14 variables, `Branch(cbc)` answering `(C1, C0)`. Its call sites are the dispatcher,
  `MUL`'s row (the one four-way `Target`: `020`/`060`/`0a0`/`0e0`), the divides' `auz`/`c`/`n`/`z`/
  `nz1`/`nz2`, `RESET`'s countdown, `MOVEM`'s `enl`, `CHK`'s `nv`, `TRAPV`'s `v` and the branches' `cc`
  (`Condition`'s fourteen, now an arm). `AuZeroOnSixBits` and `Condition(int)` are gone as properties.
  Three of the ticket's constructors are deliberately absent, and the file says why where a reader meets
  them: `NMA` is the next statement, `A2`/`A3` are `Decode.A2`/`A3` asked where consumed, `A0S` is a
  *when* whose continuations are `#93`'s — and `d4`/`d4'` has no latch (`DCR` is derived), which is `#92`'s.
- **The decode's family column is finished**: the census reads `0 / 0` on both tables with an empty
  queue. `#90` does not touch `A1`.
- **Every `Vector` arm is documentation.** No script raises a vector for a family the decode calls legal;
  the scripts' `EnterExceptionAsync` arms stay as the ROM's refusal. A slice that changes *when* a trap is
  taken is a frame change.
- **The dispatch is statements since `#172`**: `Claim(path); return Script(op);` at every arm, and a task
  may never be an *expression* — `tools/cpu-dissection`'s generated C variant rewrites `return E;` in a
  void method but not a `switch`/ternary over tasks (trap 4).
- **The bench builds and replays**: `check` replays a 120-frame capture (2 064 384 cycles) to the same end
  state in all four variants. The capture at `/opt/data/cache/dissect-172` belongs to `8a9c5b4`; this
  branch changes no bus instant (both folds byte-identical), so it should still replay — if it throws at
  the first divergent instant, re-take it with `references/dissection-bench.md`'s recipe rather than
  debugging the bench.

## 2. What the ticket asked, and where each part is now

1. **The two word formats** — `FormatI(Ty)` and `FormatII(Nmba, Cbc)` in `M68000.Sequencer.cs`, each
   constructed by the site that chooses the transition. The patent's other three Format I fields are
   facts the tree states elsewhere (`FC` = `AccessClass`, `NMA` = the next statement, `C/I` = the queue's
   shifts): the header names each, because a second name would be an alias.
2. **The four-way branch** — `Branch(cbc)` → `(C1, C0)`; `FormatII.Target` substitutes them at bits 7:6.
   The die's 21 codes are 15 variables (the six inverses compute their base's level; the inversion is the
   row's slot order), minus `d4`/`d4'` — 19 members. `MUL`'s row is the one four-way reader.
3. **The exception addresses** — `A0` is `NextByA0`, read by the dispatcher at a boundary; `A0S` has no
   constructor: its two sites differ in the continuation (no frame, a group-0 frame), which is `#93`'s.
4. **The wait-state rule** — `ClocksAsync`'s remarks: a microword is two clocks, a bus state four, and a
   wait stretches that wait instead of costing a counter.

The witness was the **absence** of a behaviour change, and it held: the corpus on both columns, the golden,
the vectors and the fold pair byte-identical to the parent's (the after-record's table).

Read before the first line: `research/m68000-silicon-implementation.md` §6–§8 (the microcycle rule and the
two word formats), `design/cpu-scripts.md` (the MAME-name→C# table and the recipe), ADR 0015 §2, §5 and
§10, and `#88`/`#86` (the pins and the latches the sequencer names).

## 3. The bar to reproduce (`90-sequencer`, measured 2026-12-06 16:00 UTC)

`decode-golden` 65 536/65 536 (`Illegal` 19 721) · `decode-vectors` **60 167 / 60 167** (5 369 runtime) ·
census **0 / 0**, empty queue · MAME **317 500 / 317 500 state and exact-clock**, 127 files · CLK
**863 265 / 1 000 060** beside it (819 372 exact-clock, unmoved) · folds **`abaa6970…` / `781ad6cc…`** —
the blessed pair, read by the gate's Debug `boot --frames 1400`: desktop executed 787, 39 077.2 pops a
frame, 6 203 508 instructions, 6 799 exceptions, 14 730 751 bus cycles · at `--frames 800` the pair is
`92d362bc…` / `524c2002…`, and it is identical on the parent and the branch · gate **PASS**
`runs/20261206T153143Z` (G8 **5.67** of 6.66, 5.95 on the desktop, n 936, load 0.88) · `cpu-dissection`:
`gen.py` + Release of both variants, and `check` replays 2 064 384 cycles to the same end state in
A/B/C/D · shape check `scripts/cpu-shape-check.sh f6fdef2` **PASS** `runs/20261206T154532Z` — four rows:
corpus both columns, the blessed folds, G8 median **+0.17 ms** (parent 6.56/5.90/5.68 against child
6.13/5.86/6.14 over the run; desktop 6.90/6.17/5.87 against 6.45/6.34/6.25, 149 frames a side) inside the
`parent + 0.3` rule, and the interface (cpu-surface frozen, `gen.py` + both variants). The earlier shape
checks' two verdicts on one machine code (`…145606Z` PASS −0.17 ms, `…150336Z` FAIL +0.56 ms) are `#176`'s
datum and are not re-litigated here.

## 4. Traps, named before the first line

1. **The folds are the witness, and this half must not move them.** `abaa6970…` / `781ad6cc…` with the
   desktop executed at 787 — quote both, quote `instructions`/`bus_cycles` so a moved fold cannot be read
   as a workload change, and **quote the command**: that pair is the gate's `--frames 1400` boot's;
   `boot --frames 800` reads `92d362bc…` / `524c2002…`, and the shape check compares parent ↔ child
   there.
2. **G8 cannot be graded while another session boots on this host** (`#176`, filed with numbers): three
   sibling worktrees are live today, and identical code reads deltas of −0.37 … +0.82 ms. Before the three
   pairs, sample `ps -eo **exe**` — not `ps -eo args | grep`, which matches its own pipe and reads "busy"
   forever — wait for a quiet box, and quote the **parent's absolute** beside the child's.
3. **Do not give the vocabulary a state it does not have.** ADR 0015 §2: a nested type is a *place*, not a
   name, and `#88`/`#86`'s latches are the state the vocabulary names — a `FormatI` is constructed by the
   transition that emits it, never stored on the chip.
4. **A task may never be an *expression* in the code of record** (`#172`): `tools/cpu-dissection` links
   `src/TheST.Machine/Cpu/*.cs` by glob and its generated C variant deletes `await`, so a `switch`/ternary
   over tasks is not expressible. A statement per case.
5. **Slices are methods and the corpus is 10 s**: commit each verified slice before the next — a live
   session's `git commit -a` on a shared clone sweeps uncommitted edits into its own commit.
6. **The interface row is green — from now on a red one is yours.** `gen.py` plus a Release build of both
   generated variants is that row; the repair path is `references/dissection-bench.md`.

## 5. Reading list

`#90`'s body and its comment of 2026-12-06 (the timing half's census, slices and witnesses) · `#82` (the
campaign and the map) · `#88`, `#86`, `#87`, `#85` (the pins, the latches, the address machine, the frozen
surface) · ADR 0015 §2, §5, §5.1, §10 · `research/m68000-silicon-implementation.md` §6–§8 ·
`design/cpu-scripts.md` (the recipe — it no longer points at a deleted file) · `#172` (PR #175) ·
`docs/handoffs/the-st-90-after-the-status-immediates.md` · `tools/cpu-dissection/README.md` ·
`references/dissection-bench.md` · `#176` (the G8 host).
