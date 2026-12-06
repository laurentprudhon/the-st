# `#90` brief — the sequencer, second half: the vocabulary

**Revised** 2026-12-06 15:05 UTC on `wslc`, after the timing half landed. **Tree**: `main` is `f6fdef2`;
the work is on **branch `90-sequencer`** (`/opt/data/the-st-wt/90-sequencer`), four commits, **PR #179**
(`9 files, +135 −533`). The readings in §1/§3 were re-taken on that branch at 15:00 UTC, not inherited.

**Next ticket**: **`#90`**, its **vocabulary half** — the timing half is finished (§1). Nothing in the
campaign is open beside `#91`/`#92`/`#93`, and none of them is a prerequisite.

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
- **The vocabulary half is untouched**: `FormatI`, `FormatII`, `NextByNma`, `NextByA1`/`A2`/`A3`,
  `NextByA0`, `NextByA0S` and `Branch(Condition)` **do not exist anywhere in the tree**. The decode's PLA
  terms are `Decode.A1`/`A2`/`A3` in `M68000.Decode.cs`; grep each name before designing, and treat §2 as
  what to build, not as a rename of what is there.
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

## 2. What the ticket asks, now only the vocabulary

1. **The two word formats** (`research/m68000-silicon-implementation.md` §8) as named types: `FormatI`
   (FC, NMA, C/I, TY) and `FormatII` (NMBA, CBC) — a small `record struct` per format with the fields the
   patent names, **constructed by the code that chooses the transition** (`NextByNma`, `NextByA1`,
   `NextByA2`, `NextByA3`, `NextByA0`, `NextByA0S`). Not a 17-bit field parse.
2. **The four-way conditional branch**: NMBA's bits 7:6 are replaced by the branch unit's C1/C0, so a
   condition selects one of four words. As C#: `Branch(Condition cbc)` returning `(c1, c0)`, one arm per
   condition the die uses (21 of Galibert's 32: `i11`, `auz`, `c`, `z`, `n`, `v`, `nz1`, `nz2`,
   `ms0`/`m01`, `ze`, `nv`, `d4`, `enl`, `cc`, plus inverted forms) — each arm named after the condition.
3. **The exception addresses** `A0` (replaces A1 at a boundary when an exception is pending) and `A0S`
   (overrides immediately for reset, bus error, address error).
4. **The wait-state rule** (a wait stretches the current microword, §6.1) as a comment where the charge
   meets the bus answer — it is already the engine's behaviour, and saying so is the point.

Their witness is the **absence** of a behaviour change — the corpus, the folds, the golden. Do not mix a
timing edit into these commits, and do not mix these into a timing one.

Read before the first line: `research/m68000-silicon-implementation.md` §6–§8 (the microcycle rule and the
two word formats), `design/cpu-scripts.md` (the MAME-name→C# table and the recipe), ADR 0015 §2, §5 and
§10, and `#88`/`#86` (the pins and the latches the sequencer names).

## 3. The bar to reproduce (`90-sequencer`, measured 2026-12-06 15:00 UTC)

`decode-golden` 65 536/65 536 (`Illegal` 19 721) · `decode-vectors` **60 167 / 60 167** (5 369 runtime) ·
census **0 / 0**, empty queue · MAME **317 500 / 317 500 state and exact-clock**, 127 files · folds
`run.digest` `abaa6970…`, `run.stream` `781ad6cc…`, desktop executed 787, 39 077.2 pops a frame, 6 203 508
instructions, 6 799 exceptions, 14 730 751 bus cycles · gate **PASS** `runs/20261206T144745Z` (G8 **5.68**
of 6.66, 6.20 on the desktop, n 936) · shape checks against `f6fdef2`: `runs/20261206T145606Z` PASS and
`runs/20261206T150336Z` **FAIL on G8 alone** — corpus 317 500 both columns, folds the blessed pair and the
interface green in both, the G8 pair the same machine code with medians −0.17 and +0.56 ms. **The G8 row is
not quoted as green**: it grades the host (#176's second comment).

## 4. Traps, named before the first line

1. **The folds are the witness, and this half must not move them.** `abaa6970…` / `781ad6cc…` with the
   desktop executed at 787 — quote both, and quote `instructions`/`bus_cycles` so a moved fold cannot be
   read as a workload change.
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
